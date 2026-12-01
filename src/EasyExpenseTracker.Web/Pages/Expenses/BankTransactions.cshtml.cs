using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;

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
            Guid Id, DateOnly Date, string Description,
            string BankCategory, decimal Amount, string Currency, BankOperationKind PlanningKind);

        public IReadOnlyList<TransactionRow> Transactions { get; private set; } = [];
        public int PageNumber { get; private set; }
        public int PageCount { get; private set; }

        [BindProperty(SupportsGet = true)]
        public string? Month { get; set; }

        public sealed record BankTotals(decimal Credits, decimal Debits)
        {
            public decimal Net => Credits - Debits;
        }

        public BankTotals? MonthlyTotals { get; private set; }

        public sealed record CategoryDebit(string Category, decimal Amount);

        public IReadOnlyList<CategoryDebit> MonthlyDebitsByCategory { get; private set; } = [];

        public async Task<IActionResult> OnGetAsync(int p = 1)
        {
            if(!Guid.TryParse(users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            var query = db.BankTransactions.Where(item => item.UserId == userId);
            var cancellation = HttpContext.RequestAborted;

            if (!string.IsNullOrEmpty(Month))
            {
                if (!BankCalendarMonth.TryParse(Month, out var month))
                {
                    ModelState.AddModelError(nameof(Month), "Wybierz poprawny miesiąc.");
                    return Page();
                }

                var firstDay = month.FirstDay;
                var lastDay = month.LastDay;

                query = query.Where(item =>
                    item.OccuredOn >= firstDay && item.OccuredOn <= lastDay);

                var categoryTotals = await query
                    .Where(item => item.Currency == "PLN")
                    .GroupBy(item => item.BankCategory.Trim() == ""
                        ? "Bez kategorii"
                        : item.BankCategory.Trim())
                    .Select(group => new
                    {
                        Category = group.Key,
                        Credits = group.Sum(item => item.Amount > 0m ? item.Amount : 0m),
                        Debits = group.Sum(item => item.Amount < 0m ? -item.Amount : 0m)
                    })
                    .ToListAsync(cancellation);

                MonthlyTotals = new BankTotals(
                    categoryTotals.Sum(category => category.Credits),
                    categoryTotals.Sum(category => category.Debits));
                MonthlyDebitsByCategory = categoryTotals
                    .Where(category => category.Debits > 0m)
                    .OrderByDescending(category => category.Debits)
                    .ThenBy(category => category.Category, StringComparer.Ordinal)
                    .Select(category => new CategoryDebit(category.Category, category.Debits))
                    .ToArray();
            }

            var count = await query.CountAsync(cancellation);
            PageCount = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
            PageNumber = Math.Clamp(p, 1, PageCount);

            Transactions = await query
                .OrderByDescending(item => item.OccuredOn)
                .ThenByDescending(item => item.Id)
                .Skip((PageNumber - 1) * PageSize)
                .Take(PageSize)
                .Select(item => new TransactionRow(
                    item.Id, item.OccuredOn, item.Description, item.BankCategory,
                    item.Amount, item.Currency, item.PlanningKind))
                .ToListAsync(cancellation);
            return Page();
        }

        public async Task<IActionResult> OnPostSetPlanningKindAsync(Guid id, BankOperationKind? kind, int p = 1)
        {
            if (!Guid.TryParse(users.GetUserId(User), out var userId))
                return Challenge();

            if (!ModelState.IsValid || kind is not BankOperationKind selected || !Enum.IsDefined(selected))
                return BadRequest();

            var updated = await db.BankTransactions
                .Where(item => item.Id == id && item.UserId == userId &&
                    (selected != BankOperationKind.OneOffIncome || item.Amount > 0m))
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.PlanningKind, selected),
                    HttpContext.RequestAborted);

            return updated > 0 ? RedirectToPage(new { Month, p }) : NotFound();
        }
    }
}
