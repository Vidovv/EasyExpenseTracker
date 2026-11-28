using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public sealed class BankTransactionsModel(
        ApplicationDbContext db,
        UserManager<ApplicationUser> users) : PageModel
    {
        private const int PageSize = 50;

        public sealed record TransactionRow(
            DateOnly Date, string Description, string BankCategory,
            decimal Amount, string Currency);

        public IReadOnlyList<TransactionRow> Transactions { get; private set; } = [];
        public int PageNumber { get; private set; }
        public int PageCount { get; private set; }
        public async Task<IActionResult> OnGetAsync(int p = 1)
        {
            if(!Guid.TryParse(users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            var query = db.BankTransactions.Where(item => item.UserId == userId);
            var cancellation = HttpContext.RequestAborted;

            var count = await query.CountAsync(cancellation);
            PageCount = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
            PageNumber = Math.Clamp(p, 1, PageCount);

            Transactions = await query
                .OrderByDescending(item => item.OccuredOn)
                .ThenByDescending(item => item.Id)
                .Skip((PageNumber - 1) * PageSize)
                .Take(PageSize)
                .Select(item => new TransactionRow(
                    item.OccuredOn, item.Description, item.BankCategory,
                    item.Amount, item.Currency))
                .ToListAsync(cancellation);
            
            return Page();
        }
    }
}
