namespace EasyExpenseTracker.Web.Models
{
    public class BankTransaction
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public DateOnly OccuredOn { get; set; }
        public string Description { get; set; } = string.Empty;
        public string BankCategory { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public BankOperationKind PlanningKind { get; set; }
        public string ImportFileHash { get; set; } = string.Empty;
        public int ImportRowNumber { get; set; }
    }
}
