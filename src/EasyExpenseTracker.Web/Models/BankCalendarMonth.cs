using System.Globalization;

namespace EasyExpenseTracker.Web.Models;

internal readonly record struct BankCalendarMonth(DateOnly FirstDay)
{
    public DateOnly LastDay => new(FirstDay.Year, FirstDay.Month,
        DateTime.DaysInMonth(FirstDay.Year, FirstDay.Month));

    public static BankCalendarMonth Containing(DateOnly date) => new(new DateOnly(date.Year, date.Month, 1));

    public static BankCalendarMonth LatestCompletedThrough(DateOnly end, DateOnly today)
    {
        var reference = end < today ? end : today.AddDays(-1);
        var month = Containing(reference);
        return reference < month.LastDay && month.FirstDay > DateOnly.MinValue
            ? new(month.FirstDay.AddMonths(-1))
            : month;
    }

    public bool CanEstimateFrom(BankStatementPeriod? period, DateOnly today) =>
        LastDay < today && period?.Covers(FirstDay, LastDay) == true;

    public static bool TryParse(string? value, out BankCalendarMonth month)
    {
        var parsed = DateOnly.TryParseExact($"{value}-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var firstDay);
        month = new(firstDay);
        return parsed;
    }

    public override string ToString() => FirstDay.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
