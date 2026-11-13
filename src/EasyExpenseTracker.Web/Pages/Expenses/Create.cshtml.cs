using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    [Authorize]
    public sealed class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _users;

        public CreateModel(ApplicationDbContext db, UserManager<ApplicationUser> users)
        {
            _db = db;
            _users = users;
        }

        [BindProperty]
        public ExpenseInput Input { get; set; } = new();

        [TempData]
        public string? StatusMessage { get; set; }

        public void OnGet()
        {
        }
        public async Task<IActionResult> OnPostAsync()
        {
            if (!Guid.TryParse(_users.GetUserId(User), out var userId))
                return Challenge();

            if(!ModelState.IsValid || Input.OccurredOn is not DateOnly occuredOn)
                return Page();

            var amountText = Input.Amount.Trim().Replace(',', '.');
            if(!decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal amount)
                || amount <= 0
                || amount > 9_999_999_999m
                || decimal.Round(amount, 2) != amount)
            {
                ModelState.AddModelError("Input.Amount", "Podaj dodatnią kwotę z dokładnością do groszy.");
                return Page();
            }

            var expense = new Expense
            {
                UserId = userId,
                OccurredOn = occuredOn,
                Description = Input.Description?.Trim() ?? string.Empty,
                Amount = amount
            };

            _db.Expenses.Add(expense);
            await _db.SaveChangesAsync();

            StatusMessage = "Wydatek został zapisany.";
            return RedirectToPage();
        }
        public sealed class  ExpenseInput
        {
            [Required]
            public DateOnly? OccurredOn { get; set; }
            
            [Required, StringLength(200)]
            public string? Description { get; set; } = string.Empty;

            [Required]
            public string Amount { get; set; } = string.Empty;
        }
    }
}
