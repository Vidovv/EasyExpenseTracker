using System.Linq.Expressions;

namespace EasyExpenseTracker.Web.Models;

public sealed record SavingsGoalSummary(
    Guid Id, string Name, DateOnly TargetDate, decimal TargetAmount, decimal SavedAmount)
{
    internal static readonly Expression<Func<SavingsGoal, SavingsGoalSummary>> Projection =
        goal => new SavingsGoalSummary(
            goal.Id,
            goal.Name,
            goal.TargetDate,
            goal.TargetAmount,
            goal.Contributions.Sum(contribution => (decimal?)contribution.Amount) ?? 0m);

    public decimal RemainingAmount => Math.Max(0m, TargetAmount - SavedAmount);
    public decimal Progress => Math.Min(1m, SavedAmount / TargetAmount);
}
