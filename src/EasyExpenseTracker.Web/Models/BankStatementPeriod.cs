namespace EasyExpenseTracker.Web.Models;

public sealed class BankStatementPeriod
{
    public Guid StatementId { get; set; }
    public BankTransaction Statement { get; set; } = null!;
    public DateOnly CoveredFrom { get; set; }
    public DateOnly CoveredTo { get; set; }

    public bool Covers(DateOnly from, DateOnly to) => CoveredFrom <= from && CoveredTo >= to;
}
