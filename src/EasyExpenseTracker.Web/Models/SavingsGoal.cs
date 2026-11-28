namespace EasyExpenseTracker.Web.Models;

public sealed class SavingsGoal
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal TargetAmount { get; set; }
    public DateOnly CreatedOn { get; set; }
    public DateOnly TargetDate { get; set; }
    public ICollection<SavingsContribution> Contributions { get; } = new List<SavingsContribution>();
}
