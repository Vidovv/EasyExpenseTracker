using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Models;
using EasyExpenseTracker.Web.Identity;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _users;

        public IndexModel(ApplicationDbContext db, UserManager<ApplicationUser> users)
        {
            _db = db;
            _users = users;
        }

        public IReadOnlyList<Expense> Expenses { get; set; } = [];

        [BindProperty(SupportsGet = true)]
        public DateOnly? From { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateOnly? To { get; set; }

        [BindProperty(SupportsGet = true)]
        public ExpenseCategory? Category { get; set; }

        public decimal Total => Expenses.Sum(expense => expense.Amount);
        public sealed record CategoryTotal(ExpenseCategory Category, decimal Amount);

        public IEnumerable<CategoryTotal> TotalsByCategory => Expenses
            .GroupBy(expense => expense.Category)
            .Select(group => new CategoryTotal(group.Key, group.Sum(expense => expense.Amount)))
            .OrderByDescending(row => row.Amount);

        public async Task<IActionResult> OnGetAsync()
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            if (From is DateOnly start && To is DateOnly end && start > end)
            {
                ModelState.AddModelError(nameof(To), "Data końcowa musi być równa dacie początkowej lub późniejsza.");
            }

            if (!ModelState.IsValid)
            {
                return Page();
            }

            var query = _db.Expenses
                .AsNoTracking()
                .Where(expense => expense.UserId == userId);

            if (From is DateOnly fromDate)
                query = query.Where(expense => expense.OccurredOn >= fromDate);

            if (To is DateOnly toDate)
                query = query.Where(expense => expense.OccurredOn <= toDate);

            if (Category is ExpenseCategory category)
            {
                query = query.Where(expense => expense.Category == category);
            }

            Expenses = await query
                .OrderByDescending(expense => expense.OccurredOn)
                .ToListAsync();

            return Page();
        }
    }
}
