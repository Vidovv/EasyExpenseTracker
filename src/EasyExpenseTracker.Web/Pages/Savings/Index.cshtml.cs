using System.ComponentModel.DataAnnotations;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Pages.Savings;

[Authorize]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock) : PageModel
{
    [BindProperty]
    public GoalInput Input { get; set; } = new();

    [BindProperty]
    public Guid RequestId { get; set; }

    public IReadOnlyList<SavingsGoalSummary> Goals { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        RequestId = Guid.NewGuid();
        await LoadGoalsAsync(userId);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (RequestId == Guid.Empty)
            return BadRequest();

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        if (Input.TargetDate < today)
            ModelState.AddModelError("Input.TargetDate", "Wybierz termin od dzisiaj.");

        var name = Input.Name?.Trim();
        if (name?.Contains('\0') == true)
            ModelState.AddModelError("Input.Name", "Nazwa zawiera niedozwolony znak.");

        if (!MoneyAmount.TryParsePositive(Input.TargetAmount, out var targetAmount))
            ModelState.AddModelError("Input.TargetAmount", "Podaj dodatnią kwotę z dokładnością do groszy.");

        if (!ModelState.IsValid || Input.TargetDate is not DateOnly targetDate || name is null)
        {
            await LoadGoalsAsync(userId);
            return Page();
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO eet."SavingsGoals" ("Id", "UserId", "Name", "TargetAmount", "CreatedOn", "TargetDate")
            VALUES ({RequestId}, {userId}, {name}, {targetAmount}, {today}, {targetDate})
            ON CONFLICT ("Id") DO NOTHING
            """, HttpContext.RequestAborted);

        return RedirectToPage("./Details", new { id = RequestId });
    }

    private async Task LoadGoalsAsync(Guid userId)
    {
        Goals = await db.SavingsGoals
            .Where(goal => goal.UserId == userId)
            .OrderBy(goal => goal.TargetDate)
            .ThenBy(goal => goal.Id)
            .Select(SavingsGoalSummary.Projection)
            .ToListAsync(HttpContext.RequestAborted);
    }

    public sealed class GoalInput
    {
        [Required(ErrorMessage = "Podaj nazwę celu.")]
        [StringLength(100, ErrorMessage = "Nazwa może mieć najwyżej 100 znaków.")]
        public string Name { get; set; } = string.Empty;

        public string? TargetAmount { get; set; }

        [Required(ErrorMessage = "Podaj termin.")]
        public DateOnly? TargetDate { get; set; }
    }
}
