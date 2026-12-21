using System.ComponentModel.DataAnnotations;
using EasyExpenseTracker.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyExpenseTracker.Web.Pages.Account
{
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("registration")]
    public sealed class RegisterModel : PageModel
    {
        private readonly UserManager<ApplicationUser>? _users;
        
        public RegisterModel(UserManager<ApplicationUser>? users = null)
        {
            _users = users;
        }

        [BindProperty]
        public RegisterInput Input { get; set; } = new();

        [TempData]
        public string? StatusMessage { get; set; }

        public IActionResult OnGet()
        {
            return _users is null ? NotFound() : Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if(_users is null)
                return NotFound();

            if(!ModelState.IsValid)
                return Page();

            var email = Input.Email.Trim();
            var user = new ApplicationUser { UserName = email, Email = email };
            var result = await _users.CreateAsync(user, Input.Password);

            if(!result.Succeeded)
            {
                ModelState.AddModelError(string.Empty, "Nie udało się utworzyć konta. Sprawdź dane formularza");
                return Page();
            }

            StatusMessage = "Konto zostało utworzone. Możesz się teraz zalogować.";
            return RedirectToPage();
        }

        public sealed class RegisterInput
        {
            [Required, EmailAddress, StringLength(256)]
            public string Email { get; set; } = string.Empty;

            [Required, StringLength(128, MinimumLength = 15)]
            public string Password { get; set; } = string.Empty;
        }

    }
}
