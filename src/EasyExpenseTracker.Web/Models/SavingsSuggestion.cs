namespace EasyExpenseTracker.Web.Models;

internal static class SavingsSuggestions
{
    public static IReadOnlyList<SavingsSuggestion> Build(IEnumerable<(string Category, decimal Outflows)> debits, int months)
    {
        return debits.GroupBy(item => item.Category, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Category = group.Key,
                Average = group.Sum(item => item.Outflows) / months,
                Action = ReviewAction(group.Key)
            })
            .Where(item => item.Action is not null)
            .Select(item => new SavingsSuggestion(item.Category, item.Average,
                decimal.Round(item.Average / 10m, 2, MidpointRounding.ToZero), item.Action!))
            .Where(item => item.Reduction > 0m)
            .OrderByDescending(item => item.Reduction)
            .ThenBy(item => item.Category, StringComparer.Ordinal)
            .Take(3)
            .ToArray();
    }

    private static string? ReviewAction(string category)
    {
        var name = category.ToLowerInvariant();
        if (name.Contains("subskrypc") || name.Contains("streaming"))
            return "Sprawdź, z których płatnych usług korzystasz najrzadziej.";

        if (name.Contains("restaurac") || name.Contains("gastronom") || name.Contains("kawiar") ||
            name.Contains("na mieście") || name.Contains("fast food"))
            return "Sprawdź, czy jeden posiłek na mieście możesz zastąpić posiłkiem w domu.";

        if (name.Contains("rozryw") || name is "hobby" or "gry" or "kino")
            return "Sprawdź, czy część płatnych aktywności możesz zastąpić bezpłatnymi.";

        if (name.Contains("odzież") || name.Contains("ubrani") || name.Contains("zakupy internet"))
            return "Przejrzyj planowane zakupy i odłóż te, które mogą poczekać.";

        return null;
    }
}

public sealed record SavingsSuggestion(string Category, decimal MonthlyAverage, decimal Reduction, string Action);
