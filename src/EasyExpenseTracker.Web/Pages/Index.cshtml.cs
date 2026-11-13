using EasyExpenseTracker.Web.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyExpenseTracker.Web.Pages;

public class IndexModel : PageModel
{
    private readonly SignInManager<ApplicationUser>? _signIn;

    public IndexModel(SignInManager<ApplicationUser>? signIn = null)
    {
        _signIn = signIn;
    }

    public void OnGet()
    {

    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        if(_signIn is null)
            return NotFound();

        await _signIn.SignOutAsync();
        return RedirectToPage("/Index");
    }

}
