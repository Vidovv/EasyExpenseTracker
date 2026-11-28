using EasyExpenseTracker.Web.Models;

using System.ComponentModel.DataAnnotations;

namespace EasyExpenseTracker.Web.Pages.Expenses
{
    public sealed class ExpenseInput
    {
        [Required]
        public DateOnly? OccurredOn { get; set; }

        [Required, StringLength(200)]
        public string? Description { get; set; } = string.Empty;

        [Required]
        public string Amount { get; set; } = string.Empty;
        public ExpenseCategory Category { get; set; }
        public bool TryGetAmount(out decimal amount) => MoneyAmount.TryParsePositive(Amount, out amount);
    }
}
