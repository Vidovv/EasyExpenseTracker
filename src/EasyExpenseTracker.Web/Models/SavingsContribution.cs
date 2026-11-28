namespace EasyExpenseTracker.Web.Models;

public sealed class SavingsContribution
{
    public Guid Id { get; set; }
    public Guid GoalId { get; set; }
    public SavingsGoal Goal { get; set; } = null!;
    public decimal Amount { get; set; }
    public DateOnly OccurredOn { get; set; }
}
