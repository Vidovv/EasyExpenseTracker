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
    public sealed class DeleteModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _users;

        public DeleteModel(ApplicationDbContext db, UserManager<ApplicationUser> users)
        {
            _db = db;
            _users = users;
        }

        public Expense? Expense { get; set; }

        public async Task<IActionResult> OnGetAsync([FromRoute] Guid id)
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            Expense = await _db.Expenses
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId);

            return Expense is null ? NotFound() : Page();
        }

        public async Task<IActionResult> OnPostAsync([FromRoute] Guid id)
        {
            if(!Guid.TryParse(_users.GetUserId(User), out var userId))
            {
                return Challenge();
            }

            var deleted = await _db.Expenses
                .Where(item => item.Id == id && item.UserId == userId)
                .ExecuteDeleteAsync();

            return deleted == 1 ? RedirectToPage("/Expenses/Index") : NotFound();
        }

    }
}
