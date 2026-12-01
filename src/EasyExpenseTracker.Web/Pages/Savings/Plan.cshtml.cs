using System.Data;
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
public sealed class PlanModel(ApplicationDbContext db, UserManager<ApplicationUser> users, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public int Months { get; set; } = SavingsHistory.DefaultMonths;

    [BindProperty(SupportsGet = true)]
    public Guid? GoalId { get; set; }

    [BindProperty]
    public string? Reserve { get; set; }

    public IReadOnlyList<int> Periods => SavingsHistory.Periods;
    public IReadOnlyList<BankStatementChoice> Statements { get; private set; } = [];
    public IReadOnlyList<BankStatementChoice> UnconfirmedStatements { get; private set; } = [];
    public IReadOnlyList<SavingsGoalSummary> Goals { get; private set; } = [];
    public IReadOnlyList<SavingsSuggestion> Suggestions { get; private set; } = [];
    public IReadOnlyList<TimelinePoint> Timeline { get; private set; } = [];
    public HistoryPeriod? History { get; private set; }
    public SavingsGoalSummary? Goal { get; private set; }
    public SavingsPlan? Plan { get; private set; }
    public SavingsSuggestion? AppliedSuggestion { get; private set; }
    public Projection? BaseProjection { get; private set; }
    public Projection? AdjustedProjection { get; private set; }
    public DateOnly Today { get; private set; }
    public decimal? RequiredMonthlyAmount { get; private set; }
    public string? SuggestionMessage { get; private set; }

    public Task<IActionResult> OnGetAsync() => ShowPlanAsync();
    public Task<IActionResult> OnPostAsync() => ShowPlanAsync();
    public Task<IActionResult> OnPostTryAsync(string? suggestion) => ShowPlanAsync(suggestion);

    private async Task<IActionResult> ShowPlanAsync(string? suggestion = null)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        var cancellation = HttpContext.RequestAborted;
        Today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        Goals = await db.SavingsGoals.Where(item => item.UserId == userId)
            .OrderBy(item => item.TargetDate).ThenBy(item => item.Id)
            .Select(SavingsGoalSummary.Projection).ToListAsync(cancellation);

        if (GoalId is Guid goalId)
        {
            Goal = Goals.SingleOrDefault(item => item.Id == goalId);
            if (Goal is null)
                return NotFound();
        }

        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        Statements = await BankStatements.ForUser(db, userId).ToListAsync(cancellation);
        if (Statements.Count == 0)
            return Page();

        var confirmed = await db.BankStatementPeriods.AsNoTracking()
            .Where(item => item.Statement.UserId == userId && item.Statement.ImportRowNumber == 1)
            .Select(item => new
            {
                item.StatementId,
                Source = new SavingsHistory.Source(item.Statement.ImportFileHash, item.CoveredFrom, item.CoveredTo)
            })
            .ToListAsync(cancellation);
        var confirmedIds = confirmed.Select(item => item.StatementId).ToHashSet();
        UnconfirmedStatements = Statements.Where(item => !confirmedIds.Contains(item.Id)).ToArray();

        if (!Periods.Contains(Months))
            ModelState.AddModelError(nameof(Months), "Wybierz jeden z dostępnych okresów.");

        var reserve = 0m;
        if (!string.IsNullOrWhiteSpace(Reserve) && !MoneyAmount.TryParseNonNegative(Reserve, out reserve))
            ModelState.AddModelError(nameof(Reserve), "Podaj kwotę od zera z dokładnością do groszy.");

        if (!ModelState.IsValid)
            return Page();

        var window = SavingsHistory.SelectWindow(confirmed.Select(item => item.Source).ToArray(), Today, Months);
        if (window is null)
            return Page();

        History = new(window.From, window.To, window.MonthCount);
        var groups = await BankStatements.GroupHistoryAsync(db, userId, window, cancellation);
        await snapshot.CommitAsync(cancellation);
        Suggestions = SavingsSuggestions.Build(groups.Where(group => group.Kind == BankOperationKind.Regular && group.Outflows > 0m)
            .Select(group => (group.Category, group.Outflows)), window.MonthCount);

        if (!string.IsNullOrEmpty(suggestion))
        {
            AppliedSuggestion = Suggestions.SingleOrDefault(item => item.Category == suggestion);
            if (AppliedSuggestion is null)
                SuggestionMessage = "Ta propozycja jest już niedostępna. Wybierz jedną z aktualnych opcji.";
        }

        Plan = BankStatements.CreatePlan(groups, reserve, AppliedSuggestion?.Reduction ?? 0m, window.MonthCount);
        if (Goal is { } goal)
            ProjectGoal(goal, Plan);

        return Page();
    }

    private void ProjectGoal(SavingsGoalSummary goal, SavingsPlan plan)
    {
        var baseMonths = SavingsPlan.MonthsToGoal(goal.RemainingAmount, plan.BaseMonthlyAmount);
        var adjustedMonths = SavingsPlan.MonthsToGoal(goal.RemainingAmount, plan.AdjustedMonthlyAmount);
        BaseProjection = new(baseMonths, SavingsPlan.EstimateDate(Today, baseMonths));
        AdjustedProjection = new(adjustedMonths, SavingsPlan.EstimateDate(Today, adjustedMonths));
        RequiredMonthlyAmount = SavingsPlan.RequiredMonthlyAmount(goal.RemainingAmount, Today, goal.TargetDate);

        if (goal.RemainingAmount == 0m || plan.AdjustedMonthlyAmount == 0m)
            return;

        int[] checkpoints = [0, 1, 3, 6, 12];
        Timeline = checkpoints.Select(month => new TimelinePoint(
            month,
            Math.Min(goal.TargetAmount, goal.SavedAmount + month * plan.BaseMonthlyAmount),
            Math.Min(goal.TargetAmount, goal.SavedAmount + month * plan.AdjustedMonthlyAmount))).ToArray();
    }

    public sealed record HistoryPeriod(DateOnly From, DateOnly To, int MonthCount);
    public sealed record Projection(decimal? Months, DateOnly? Date);
    public sealed record TimelinePoint(int Month, decimal BaseAmount, decimal AdjustedAmount);
}
