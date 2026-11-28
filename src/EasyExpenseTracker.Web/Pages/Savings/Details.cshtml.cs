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
public sealed class DetailsModel(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock) : PageModel
{
    [BindProperty]
    public ContributionInput Input { get; set; } = new();

    [BindProperty]
    public Guid RequestId { get; set; }

    public SavingsGoalSummary? Goal { get; private set; }
    public IReadOnlyList<ContributionRow> RecentContributions { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (!await LoadGoalAsync(userId, id))
            return NotFound();

        RequestId = Guid.NewGuid();
        Input.OccurredOn = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (!await LoadGoalAsync(userId, id))
            return NotFound();

        if (RequestId == Guid.Empty)
            return BadRequest();

        if (Input.OccurredOn > DateOnly.FromDateTime(clock.GetLocalNow().DateTime))
            ModelState.AddModelError("Input.OccurredOn", "Data wpłaty może być najpóźniej dzisiaj.");

        if (!MoneyAmount.TryParsePositive(Input.Amount, out var amount))
            ModelState.AddModelError("Input.Amount", "Podaj dodatnią kwotę z dokładnością do groszy.");

        if (!ModelState.IsValid || Input.OccurredOn is not DateOnly occurredOn)
            return Page();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO eet."SavingsContributions" ("Id", "GoalId", "Amount", "OccurredOn")
            SELECT {RequestId}, "Id", {amount}, {occurredOn}
            FROM eet."SavingsGoals"
            WHERE "Id" = {id} AND "UserId" = {userId}
            ON CONFLICT ("Id") DO NOTHING
            """, HttpContext.RequestAborted);

        return RedirectToPage("./Details", new { id });
    }

    private async Task<bool> LoadGoalAsync(Guid userId, Guid goalId)
    {
        Goal = await db.SavingsGoals
            .Where(goal => goal.Id == goalId && goal.UserId == userId)
            .Select(SavingsGoalSummary.Projection)
            .SingleOrDefaultAsync(HttpContext.RequestAborted);

        if (Goal is null)
            return false;

        RecentContributions = await db.SavingsContributions
            .Where(item => item.GoalId == goalId && item.Goal.UserId == userId)
            .OrderByDescending(item => item.OccurredOn)
            .ThenByDescending(item => item.Id)
            .Take(20)
            .Select(item => new ContributionRow(item.OccurredOn, item.Amount))
            .ToListAsync(HttpContext.RequestAborted);

        return true;
    }

    public sealed record ContributionRow(DateOnly Date, decimal Amount);

    public sealed class ContributionInput
    {
        [Required(ErrorMessage = "Podaj datę wpłaty.")]
        public DateOnly? OccurredOn { get; set; }

        public string? Amount { get; set; }
    }
}
