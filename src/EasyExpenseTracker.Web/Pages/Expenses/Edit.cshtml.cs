using System.Globalization;

using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Models;
using EasyExpenseTracker.Web.Identity;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    public sealed class EditModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _users;

        public EditModel(ApplicationDbContext db, UserManager<ApplicationUser> users)
        {
            _db = db;
            _users = users;
        }

        public Guid ExpenseId { get; private set; }

        [BindProperty]
        public ExpenseInput Input { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(Guid id)
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }
            var expense = await _db.Expenses
                        .AsNoTracking()
                        .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId);

            if(expense is null)
            {
                return NotFound();
            }

            ExpenseId = expense.Id;
            Input = new ExpenseInput
            {
                OccurredOn = expense.OccurredOn,
                Description = expense.Description,
                Category = expense.Category,
                Amount = expense.Amount.ToString("F2", CultureInfo.InvariantCulture)
            };


            return Page();
        }

        public async Task<IActionResult> OnPostAsync([FromRoute] Guid id)
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            ExpenseId = id;
            var ownedExpense = _db.Expenses.Where(item => item.Id == id && item.UserId == userId);

            var validAmount = Input.TryGetAmount(out var amount);
            if(ModelState.IsValid && !validAmount)
            {
                ModelState.AddModelError("Input.Amount", "Podaj kwotę z dokładnością do groszy.");
            }

            if(!ModelState.IsValid || Input.OccurredOn is not DateOnly occurredOn)
            {
                return await ownedExpense.AnyAsync() ? Page() : NotFound();
            }

            var description = Input.Description!.Trim();
            var updated = await ownedExpense.ExecuteUpdateAsync(setters => setters
                .SetProperty(e => e.OccurredOn, occurredOn)
                .SetProperty(e => e.Description, description)
                .SetProperty(e => e.Amount, amount)
                .SetProperty(e => e.Category, Input.Category));

            return updated == 1 ? RedirectToPage("/Expenses/Index") : NotFound();

        }
    }
}
