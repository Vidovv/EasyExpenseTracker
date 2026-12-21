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

            var result = await _signIn.PasswordSignInAsync(
                Input.Email.Trim(), Input.Password,
                isPersistent: false, lockoutOnFailure: true);

            if (result.Succeeded)
                return RedirectToPage("/Index");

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
