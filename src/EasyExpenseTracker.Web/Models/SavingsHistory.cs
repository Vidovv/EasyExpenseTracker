namespace EasyExpenseTracker.Web.Models;

internal static class SavingsHistory
{
    public const int DefaultMonths = 3;
    public static IReadOnlyList<int> Periods { get; } = [1, 3, 6, 12, 24];

    public sealed record Source(string ImportKey, DateOnly From, DateOnly To);

    public sealed record Window(DateOnly From, DateOnly To, int MonthCount, IReadOnlyList<string> DailySources)
    {
        public bool Uses(DateOnly date, string importKey) =>
            DailySources[date.DayNumber - From.DayNumber] == importKey;
    }

    public static Window? SelectWindow(IReadOnlyList<Source> sources, DateOnly today, int requestedMonths)
    {
        if (today == DateOnly.MinValue)
            return null;

        var periods = new List<(DateOnly From, DateOnly To)>();
        foreach (var source in sources.OrderBy(source => source.From))
        {
            if (periods.Count > 0 && source.From.DayNumber <= periods[^1].To.DayNumber + 1)
            {
                if (source.To > periods[^1].To)
                    periods[^1] = (periods[^1].From, source.To);
            }
            else
            {
                periods.Add((source.From, source.To));
            }
        }

        for (var index = periods.Count - 1; index >= 0; index--)
        {
            var (periodStart, periodEnd) = periods[index];
            var latest = BankCalendarMonth.LatestCompletedThrough(periodEnd, today);
            if (latest.FirstDay < periodStart || latest.LastDay >= today || latest.LastDay > periodEnd)
                continue;

            var startMonth = BankCalendarMonth.Containing(periodStart);
            var fullMonths = (latest.FirstDay.Year - startMonth.FirstDay.Year) * 12
                + latest.FirstDay.Month - startMonth.FirstDay.Month
                + (startMonth.FirstDay == periodStart ? 1 : 0);
            var months = Math.Min(requestedMonths, fullMonths);
            var start = latest.FirstDay.AddMonths(1 - months);
            var end = latest.LastDay;
            var orderedSources = sources.Where(source => source.From <= end && source.To >= start)
                .OrderByDescending(source => source.To)
                .ThenBy(source => source.From)
                .ThenBy(source => source.ImportKey, StringComparer.Ordinal)
                .ToArray();

            // A day has one source even when imported exports overlap.
            var dailySources = new string[end.DayNumber - start.DayNumber + 1];
            for (var offset = 0; offset < dailySources.Length; offset++)
            {
                var day = start.AddDays(offset);
                dailySources[offset] = orderedSources.First(source => source.From <= day && source.To >= day).ImportKey;
            }
            return new Window(start, end, months, dailySources);
        }

        return null;
    }
}
