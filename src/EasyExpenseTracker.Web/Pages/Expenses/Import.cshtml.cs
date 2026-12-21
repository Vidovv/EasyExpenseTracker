using System.Text;
using System.Security.Cryptography;

using EasyExpenseTracker.Web.Import;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    [EnableRateLimiting(ApplicationSetup.CsvPolicy)]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    [RequestSizeLimit(ImportModel.MaxCsvBytes + 64 * 1024)]
    [RequestFormLimits(
        MemoryBufferThreshold = ImportModel.MaxCsvBytes,
        MultipartBodyLengthLimit = ImportModel.MaxCsvBytes)]
    public class ImportModel : PageModel
    {
        private static readonly object PreviewGate = new();
        private const int MaxCsvBytes = 1024 * 1024;

        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _users;
        private readonly IMemoryCache _previews;

        public ImportModel(
            ApplicationDbContext db,
            UserManager<ApplicationUser> users,
            [FromKeyedServices("bank-import")] IMemoryCache previews)
        {
            _db = db;
            _users = users;
            _previews = previews;
        }

        private sealed record PendingImport(
            Guid Id, string FileHash, IReadOnlyList<BankOperationDraft> Rows);

        public Guid PreviewId { get; private set; }

        [TempData]
        public string? StatusMessage { get; set; }

        [BindProperty]
        public IFormFile? CsvFile { get; set; }

        public IReadOnlyList<BankOperationDraft> Operations { get; private set; } = [];

        public IActionResult OnPost()
        {
            if (!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }
                
            if (!ModelState.IsValid)
            {
                return Page();
            }

            if(CsvFile is not { Length: > 0} file)
            {
                ModelState.AddModelError(nameof(CsvFile), "Wybierz plik CSV z operacjami");
                return Page();
            }

            if(file.Length > MaxCsvBytes)
            {
                ModelState.AddModelError(nameof(CsvFile), "Plik może mieć maksymalnie 1 MiB");
                return Page();
            }

            if(!string.Equals(Path.GetExtension(file.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(CsvFile), "Wybierz plik z rozszerzeniem .csv");
                return Page();
            }

            string fileHash;
            using (var hashStream = file.OpenReadStream())
            {
                fileHash = Convert.ToHexString(SHA256.HashData(hashStream));
            }
                
            using var stream = file.OpenReadStream();
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
            using var reader = new StreamReader(stream, utf8, detectEncodingFromByteOrderMarks: false);

            try
            {
                var rows = BankCsvReader.Read(reader);
                if (rows.Any(row => row.Description.Contains('\0') || row.BankCategory.Contains('\0')))
                    throw new InvalidDataException("Opis lub kategoria zawiera niedozwolony znak.");

                var previewId = Guid.NewGuid();
                // The user owns one slot. A stale tab must never save its replacement.
                lock (PreviewGate)
                {
                    _previews.Set(userId, new PendingImport(previewId, fileHash, rows),
                        new MemoryCacheEntryOptions()
                            .SetSize(1)
                            .SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));
                }

                if (!_previews.TryGetValue(userId, out PendingImport? current) || current?.Id != previewId)
                {
                    ModelState.AddModelError(nameof(CsvFile),
                        "Brak miejsca na kolejny podgląd. Spróbuj za kilka minut.");
                    return Page();
                }

                PreviewId = previewId;
                Operations = rows;
            }
            catch (InvalidDataException error)
            {
                ModelState.AddModelError(nameof(CsvFile), error.Message);
            }
            catch (DecoderFallbackException)
            {
                ModelState.AddModelError(nameof(CsvFile), "Wybierz plik zapisany w kodowaniu UTF-8");
            }

            return Page();
        }
        public async Task<IActionResult> OnPostSaveAsync(
        Guid previewId, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(_users.GetUserId(User), out var userId))
                return Challenge();

            if (!ModelState.IsValid ||
                !_previews.TryGetValue(userId, out PendingImport? preview) ||
                preview is null || preview.Id != previewId)
            {
                ModelState.AddModelError(string.Empty,
                    "Podgląd jest niedostępny. Wybierz plik i wygeneruj go ponownie.");
                return Page();
            }

            if (preview.Rows.Count > BankCsvReader.MaxOperations)
            {
                ModelState.AddModelError(string.Empty, $"Plik przekracza limit {BankCsvReader.MaxOperations} operacji.");
                return Page();
            }

            var alreadySaved = await _db.BankTransactions.AnyAsync(
                item => item.UserId == userId && item.ImportFileHash == preview.FileHash,
                cancellationToken);

            if (!alreadySaved)
            {
                _db.BankTransactions.AddRange(preview.Rows.Select((row, index) => new BankTransaction
                {
                    UserId = userId,
                    OccuredOn = row.Date,
                    Description = row.Description,
                    BankCategory = row.BankCategory,
                    Amount = row.Amount,
                    Currency = row.Currency,
                    ImportFileHash = preview.FileHash,
                    ImportRowNumber = index + 1
                }));

                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException error) when (error.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_BankTransactions_UserId_ImportFileHash_ImportRowNumber"
                })
                {
                    alreadySaved = true;
                }
            }

            lock (PreviewGate)
            {
                if (_previews.TryGetValue(userId, out PendingImport? current) && current?.Id == previewId)
                    _previews.Remove(userId);
            }
            StatusMessage = alreadySaved
                ? "Ten wyciąg został już zapisany."
                : $"Zapisano operacje: {preview.Rows.Count}.";

            return RedirectToPage();
        }
    }
}
