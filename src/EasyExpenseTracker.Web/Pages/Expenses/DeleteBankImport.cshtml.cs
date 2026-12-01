using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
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
    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        OperationCount = await BankStatements.ForRow(db, userId, id)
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

        var deleted = await BankStatements.ForRow(db, userId, id)
            .ExecuteDeleteAsync(HttpContext.RequestAborted);

        return deleted > 0 ? RedirectToPage("./BankTransactions") : NotFound();
    }
}
