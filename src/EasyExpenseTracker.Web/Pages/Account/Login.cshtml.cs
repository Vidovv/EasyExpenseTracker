using System.ComponentModel.DataAnnotations;

using EasyExpenseTracker.Web.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyExpenseTracker.Web.Pages.Account
{
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
    public sealed class LoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser>? _signIn;

        public LoginModel(SignInManager<ApplicationUser>? signIn = null)
        {
            _signIn = signIn;
        }

        [BindProperty]
        public LoginInput Input { get; set; } = new();

        public IActionResult OnGet()
        {
            return _signIn is null ? NotFound() : Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (_signIn is null)
                return NotFound();

            if (!ModelState.IsValid)
                return Page();

            var users = _signIn.UserManager;
            var user = await users.FindByNameAsync(Input.Email.Trim());
            if (user is null || (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
            {
                // Approximate the password verification cost even when Identity would exit early.
                // Discard the result. No authentication or database write happens on this path.
                _ = users.PasswordHasher.HashPassword(new ApplicationUser(), Input.Password);
            }
            else
            {
                var result = await _signIn.PasswordSignInAsync(user, Input.Password,
                    isPersistent: false, lockoutOnFailure: true);
                if (result.Succeeded)
                    return RedirectToPage("/Index");
            }

            ModelState.AddModelError(string.Empty, "Nie udało się zalogować. Sprawdź wpisane dane");
            return Page();
        }

       
    }
    public sealed class LoginInput
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(128)]
        public string Password { get; set; } = string.Empty;
    }
}
