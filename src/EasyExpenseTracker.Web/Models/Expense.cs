namespace EasyExpenseTracker.Web.Models
{
    public sealed class Expense
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public DateOnly OccurredOn { get; set; }
        public string Description { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public ExpenseCategory Category { get; set; }
    }
}
