using System.Globalization;

namespace EasyExpenseTracker.Web.Models;

internal readonly record struct BankCalendarMonth(DateOnly FirstDay)
{
    public DateOnly LastDay => new(FirstDay.Year, FirstDay.Month,
        DateTime.DaysInMonth(FirstDay.Year, FirstDay.Month));

    public static bool TryParse(string? value, out BankCalendarMonth month)
    {
        var parsed = DateOnly.TryParseExact($"{value}-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var firstDay);
        month = new(firstDay);
        return parsed;
    }

    public override string ToString() => FirstDay.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
