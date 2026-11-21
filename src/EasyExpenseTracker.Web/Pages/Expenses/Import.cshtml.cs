using System.Text;

using EasyExpenseTracker.Web.Import;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    [RequestSizeLimit(ImportModel.MaxCsvBytes + 64 * 1024)]
    [RequestFormLimits(
        MemoryBufferThreshold = ImportModel.MaxCsvBytes,
        MultipartBodyLengthLimit = ImportModel.MaxCsvBytes)]
    public class ImportModel : PageModel
    {
        private const int MaxCsvBytes = 1024 * 1024;

        [BindProperty]
        public IFormFile? CsvFile { get; set; }

        public IReadOnlyList<BankOperationDraft> Operations { get; private set; } = [];

        public IActionResult OnPost()
        {
            if(!ModelState.IsValid)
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

            using var stream = file.OpenReadStream();
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
            using var reader = new StreamReader(stream, utf8, detectEncodingFromByteOrderMarks: false);

            try
            {
                Operations = BankCsvReader.Read(reader);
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
    }
}
