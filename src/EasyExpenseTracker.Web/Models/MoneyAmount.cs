using System.Globalization;

namespace EasyExpenseTracker.Web.Models;

internal static class MoneyAmount
{
    public static bool TryParsePositive(string? value, out decimal amount) =>
        TryParseNonNegative(value, out amount) && amount > 0m;

    public static bool TryParseNonNegative(string? value, out decimal amount)
    {
        var text = value?.Trim().Replace(',', '.');
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)
            && amount >= 0m
            && amount <= 9_999_999_999.99m
            && decimal.Round(amount, 2) == amount;
    }
}
