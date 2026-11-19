using EasyExpenseTracker.Web.Models;

using System.ComponentModel.DataAnnotations;
using System.Globalization;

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
        public bool TryGetAmount(out decimal amount)
        {
            var text = Amount?.Trim().Replace(',', '.');
            return decimal.TryParse(
                text, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out amount)
                && amount > 0
                && amount <= 9_999_999_999.99m
                && decimal.Round(amount, 2) == amount;
        }
    }
}
