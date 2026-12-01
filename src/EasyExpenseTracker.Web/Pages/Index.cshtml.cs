using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    TimeProvider clock,
    SignInManager<ApplicationUser>? signIn = null,
    ApplicationDbContext? db = null) : PageModel
{
    public StatementSummary? Statement { get; private set; }
    public SavingsGoalSummary? Goal { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
            return Page();

        if (db is null || !Guid.TryParse(signIn?.UserManager.GetUserId(User), out var userId))
            return Challenge();

        var cancellation = HttpContext.RequestAborted;
        Goal = await db.SavingsGoals
            .Where(goal => goal.UserId == userId &&
                (goal.Contributions.Sum(contribution => (decimal?)contribution.Amount) ?? 0m) < goal.TargetAmount)
            .OrderBy(goal => goal.TargetDate)
            .ThenBy(goal => goal.Id)
            .Select(SavingsGoalSummary.Projection)
            .FirstOrDefaultAsync(cancellation);

        var statement = await BankStatements.ForUser(db, userId).FirstOrDefaultAsync(cancellation);
        if (statement is null)
            return Page();

        var period = await db.BankStatementPeriods.AsNoTracking()
            .SingleOrDefaultAsync(item => item.StatementId == statement.Id && item.Statement.UserId == userId, cancellation);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var month = period is null
            ? BankCalendarMonth.Containing(statement.LastOperation)
            : BankCalendarMonth.LatestCompletedThrough(period.CoveredTo, today);
        var hasForecast = month.CanEstimateFrom(period, today);
        if (!hasForecast)
            month = BankCalendarMonth.Containing(statement.LastOperation);

        var operations = BankStatements.PlnForMonth(BankStatements.ForRow(db, userId, statement.Id), month);
        var groups = await BankStatements.GroupMonthAsync(operations, cancellation);
        var categories = groups.GroupBy(group => group.Category)
            .Select(group => new CategoryDebit(group.Key, group.Sum(item => item.Outflows)))
            .Where(category => category.Amount > 0m)
            .OrderByDescending(category => category.Amount)
            .ThenBy(category => category.Name, StringComparer.Ordinal)
            .Take(4)
            .ToArray();
        var recentDebits = await operations.Where(item => item.Amount < 0m)
            .OrderByDescending(item => item.OccuredOn)
            .ThenByDescending(item => item.Id)
            .Take(5)
            .Select(item => new Debit(item.OccuredOn, item.Description, item.Amount))
            .ToListAsync(cancellation);

        Statement = new StatementSummary(
            month.FirstDay,
            groups.Sum(group => group.Inflows), groups.Sum(group => group.Outflows),
            hasForecast ? BankStatements.CreatePlan(groups).RecurringSurplus : null,
            categories, recentDebits);
        return Page();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        if (signIn is null)
            return NotFound();

        await signIn.SignOutAsync();
        return RedirectToPage("/Index");
    }

    public sealed record CategoryDebit(string Name, decimal Amount);
    public sealed record Debit(DateOnly Date, string Description, decimal Amount);
    public sealed record StatementSummary(
        DateOnly Month, decimal Credits, decimal Debits, decimal? Forecast,
        IReadOnlyList<CategoryDebit> Categories, IReadOnlyList<Debit> RecentDebits)
    {
        public decimal Net => Credits - Debits;
    }
}
