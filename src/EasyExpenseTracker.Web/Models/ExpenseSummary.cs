namespace EasyExpenseTracker.Web.Models
{
    public sealed class ExpenseSummary(IReadOnlyList<Expense> expenses)
    {
        public decimal Total => expenses.Sum(expense => expense.Amount);

        public sealed record CategoryTotal(ExpenseCategory Category, decimal Amount);

        public IEnumerable<CategoryTotal> TotalsByCategory => expenses
            .GroupBy(expense => expense.Category)
            .Select(group => new CategoryTotal(group.Key, group.Sum(expense => expense.Amount)))
            .OrderByDescending(row => row.Amount);
    }
}
