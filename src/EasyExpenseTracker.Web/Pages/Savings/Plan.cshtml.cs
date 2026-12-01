using System.Globalization;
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
    public Guid? StatementId { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? GoalId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Month { get; set; }

    [BindProperty]
    public ScenarioInput Input { get; set; } = new();

    public IReadOnlyList<BankStatementChoice> Statements { get; private set; } = [];
    public IReadOnlyList<SavingsGoalSummary> Goals { get; private set; } = [];
    public IReadOnlyList<CategoryDebit> Categories { get; private set; } = [];
    public IReadOnlyList<TimelinePoint> Timeline { get; private set; } = [];
    public BankStatementPeriod? Period { get; private set; }
    public SavingsGoalSummary? Goal { get; private set; }
    public SavingsPlan? Plan { get; private set; }
    public Projection? BaseProjection { get; private set; }
    public Projection? AdjustedProjection { get; private set; }
    public decimal? RequiredMonthlyAmount { get; private set; }
    public string? MonthMessage { get; private set; }

    public Task<IActionResult> OnGetAsync() => ShowPlanAsync();
    public Task<IActionResult> OnPostAsync() => ShowPlanAsync();

    private async Task<IActionResult> ShowPlanAsync()
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        var cancellation = HttpContext.RequestAborted;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        Statements = await BankStatements.ForUser(db, userId).ToListAsync(cancellation);
        Goals = await db.SavingsGoals.Where(item => item.UserId == userId)
            .OrderBy(item => item.TargetDate).ThenBy(item => item.Id)
            .Select(SavingsGoalSummary.Projection).ToListAsync(cancellation);

        if (GoalId is Guid goalId)
        {
            Goal = Goals.SingleOrDefault(item => item.Id == goalId);
            if (Goal is null)
                return NotFound();
        }

        var statement = StatementId is Guid statementId
            ? Statements.SingleOrDefault(item => item.Id == statementId)
            : Statements.FirstOrDefault();
        if (statement is null)
            return StatementId.HasValue ? NotFound() : Page();

        StatementId = statement.Id;
        Period = await db.BankStatementPeriods.AsNoTracking()
            .SingleOrDefaultAsync(item => item.StatementId == statement.Id && item.Statement.UserId == userId,
                cancellation);
        Month ??= Period is { } period
            ? SuggestedMonth(period.CoveredTo, today).ToString()
            : statement.LastOperation.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        if (!BankCalendarMonth.TryParse(Month, out var month))
        {
            ModelState.AddModelError(nameof(Month), "Wybierz poprawny miesiąc.");
            return Page();
        }

        if (Period is null || !Period.Covers(month.FirstDay, month.LastDay) || month.LastDay >= today)
        {
            MonthMessage = "Do obliczeń wybierz zakończony miesiąc, którego wszystkie dni obejmuje potwierdzony zakres wyciągu.";
            return Page();
        }

        var groups = await BankStatements.ForRow(db, userId, statement.Id)
            .Where(item => item.Currency == "PLN" &&
                item.OccuredOn >= month.FirstDay && item.OccuredOn <= month.LastDay)
            .GroupBy(item => new
            {
                item.PlanningKind,
                Category = item.BankCategory.Trim() == "" ? "Bez kategorii" : item.BankCategory.Trim()
            })
            .Select(group => new
            {
                group.Key.PlanningKind,
                group.Key.Category,
                Inflows = group.Sum(item => item.Amount > 0m ? item.Amount : 0m),
                Outflows = group.Sum(item => item.Amount < 0m ? -item.Amount : 0m)
            })
            .ToListAsync(cancellation);

        Categories = groups.Where(group => group.PlanningKind == BankOperationKind.Regular && group.Outflows > 0m)
            .OrderByDescending(group => group.Outflows).ThenBy(group => group.Category, StringComparer.Ordinal)
            .Select(group => new CategoryDebit(group.Category, group.Outflows)).ToArray();

        var reserve = ReadAmount(Input.Reserve, "Input.Reserve");
        var reduction = ReadAmount(Input.Reduction, "Input.Reduction");
        if (reduction > 0m)
        {
            var category = Categories.SingleOrDefault(item => item.Name == Input.Category);
            if (category is null)
                ModelState.AddModelError("Input.Category", "Wybierz kategorię wydatków do zmiany.");
            else if (reduction > category.Amount)
                ModelState.AddModelError("Input.Reduction", "Obniżka nie może przekraczać wydatków w tej kategorii.");
        }

        if (!ModelState.IsValid)
            return Page();

        Plan = new SavingsPlan(
            groups.Sum(group => group.Inflows - group.Outflows),
            groups.Where(group => group.PlanningKind != BankOperationKind.OwnTransfer)
                .Sum(group => group.Inflows - group.Outflows),
            groups.Where(group => group.PlanningKind == BankOperationKind.OneOffIncome).Sum(group => group.Inflows),
            reserve, reduction);

        if (Goal is { } goal)
            BuildTimeline(goal, Plan, today);

        return Page();
    }

    private decimal ReadAmount(string? input, string field)
    {
        if (string.IsNullOrWhiteSpace(input))
            return 0m;

        if (MoneyAmount.TryParseNonNegative(input, out var parsed))
            return parsed;

        ModelState.AddModelError(field, "Podaj kwotę od zera z dokładnością do groszy.");
        return 0m;
    }

    private static BankCalendarMonth SuggestedMonth(DateOnly end, DateOnly today)
    {
        var reference = end < today ? end : today.AddDays(-1);
        var firstDay = new DateOnly(reference.Year, reference.Month, 1);
        var month = new BankCalendarMonth(firstDay);
        return reference < month.LastDay && firstDay > DateOnly.MinValue ? new(firstDay.AddMonths(-1)) : month;
    }

    private void BuildTimeline(SavingsGoalSummary goal, SavingsPlan plan, DateOnly today)
    {
        var baseMonths = SavingsPlan.MonthsToGoal(goal.RemainingAmount, plan.BaseMonthlyAmount);
        var adjustedMonths = SavingsPlan.MonthsToGoal(goal.RemainingAmount, plan.AdjustedMonthlyAmount);
        BaseProjection = new(plan.BaseMonthlyAmount, baseMonths, SavingsPlan.EstimateDate(today, baseMonths));
        AdjustedProjection = new(plan.AdjustedMonthlyAmount, adjustedMonths, SavingsPlan.EstimateDate(today, adjustedMonths));
        RequiredMonthlyAmount = SavingsPlan.RequiredMonthlyAmount(goal.RemainingAmount, today, goal.TargetDate);

        var checkpoints = new SortedSet<int> { 0, 1, 3, 6, 12 };
        if (baseMonths is > 0m and <= 120m)
            checkpoints.Add((int)baseMonths.Value);
        if (plan.Reduction > 0m && adjustedMonths is > 0m and <= 120m)
            checkpoints.Add((int)adjustedMonths.Value);

        Timeline = checkpoints.Select(month => new TimelinePoint(
            month,
            Math.Min(goal.TargetAmount, goal.SavedAmount + month * plan.BaseMonthlyAmount),
            Math.Min(goal.TargetAmount, goal.SavedAmount + month * plan.AdjustedMonthlyAmount))).ToArray();
    }

    public sealed record CategoryDebit(string Name, decimal Amount);
    public sealed record Projection(decimal MonthlyAmount, decimal? Months, DateOnly? Date);
    public sealed record TimelinePoint(int Month, decimal BaseAmount, decimal AdjustedAmount);

    public sealed class ScenarioInput
    {
        public string? Reserve { get; set; }
        public string? Category { get; set; }
        public string? Reduction { get; set; }
    }
}
