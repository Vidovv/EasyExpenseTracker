using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Pages.Expenses;

[Authorize]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DeleteBankImportModel(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users) : PageModel
{
    public Guid TransactionId { get; private set; }
    public int OperationCount { get; private set; }
    private IQueryable<BankTransaction> FindImport(Guid userId, Guid transactionId)
    {
        var owned = db.BankTransactions.Where(item => item.UserId == userId);

        var fileHashes = owned
            .Where(item => item.Id == transactionId)
            .Select(item => item.ImportFileHash);

        return owned.Where(item => fileHashes.Contains(item.ImportFileHash));
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        OperationCount = await FindImport(userId, id)
            .CountAsync(HttpContext.RequestAborted);

        if (OperationCount == 0)
            return NotFound();

        TransactionId = id;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        var deleted = await FindImport(userId, id)
            .ExecuteDeleteAsync(HttpContext.RequestAborted);

        return deleted > 0 ? RedirectToPage("./BankTransactions") : NotFound();
    }
}
