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

        public async Task<IActionResult> OnGetAsync()
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            Expenses = await _db.Expenses
                   .AsNoTracking()
                   .Where(expense => expense.UserId == userId)
                   .OrderByDescending(expense => expense.OccurredOn)
                   .ToListAsync();

            return Page();
        }
    }
}
