namespace EasyExpenseTracker.Web.Models;

public sealed record SavingsPlan(
    decimal StatementNet, decimal ExternalNet, decimal OneOffIncome, decimal Reserve, decimal Reduction)
{
    public decimal RecurringSurplus => ExternalNet - OneOffIncome;
    public decimal BaseMonthlyAmount => decimal.Round(Math.Max(0m, RecurringSurplus - Reserve), 2);
    public decimal AdjustedMonthlyAmount => decimal.Round(Math.Max(0m, RecurringSurplus + Reduction - Reserve), 2);

    public static decimal? MonthsToGoal(decimal remaining, decimal monthlyAmount)
    {
        if (remaining <= 0m)
            return 0m;

        return monthlyAmount > 0m ? decimal.Ceiling(remaining / monthlyAmount) : null;
    }

    public static DateOnly? EstimateDate(DateOnly today, decimal? months)
    {
        var available = (DateOnly.MaxValue.Year - today.Year) * 12 + DateOnly.MaxValue.Month - today.Month;
        return months is decimal count && count >= 0m && count <= available
            ? today.AddMonths((int)count)
            : null;
    }

    public static decimal? RequiredMonthlyAmount(decimal remaining, DateOnly today, DateOnly deadline)
    {
        if (remaining <= 0m)
            return 0m;

        if (deadline <= today)
            return null;

        var months = (deadline.Year - today.Year) * 12 + deadline.Month - today.Month;
        if (today.AddMonths(months) > deadline)
            months--;

        return months > 0 ? decimal.Ceiling(remaining * 100m / months) / 100m : null;
    }
}
