using EasyExpenseTracker.Web.Models;

namespace EasyExpenseTracker.UnitTests;

public sealed class SavingsHistoryTests
{
    [Fact]
    public void AdjacentAndOverlappingExportsCoverFullMonthsWithoutDoubleCountingDays()
    {
        SavingsHistory.Source[] sources =
        [
            new("earlier", new(2026, 9, 1), new(2026, 10, 15)),
            new("later", new(2026, 10, 10), new(2026, 11, 30))
        ];

        var window = Assert.IsType<SavingsHistory.Window>(SavingsHistory.SelectWindow(sources, new(2026, 12, 1), 3));
        Assert.Equal(3, window.MonthCount);
        Assert.Equal(new DateOnly(2026, 9, 1), window.From);
        Assert.Equal(new DateOnly(2026, 11, 30), window.To);
        Assert.True(window.Uses(new(2026, 10, 9), "earlier"));
        Assert.False(window.Uses(new(2026, 10, 10), "earlier"));
        Assert.True(window.Uses(new(2026, 10, 10), "later"));
    }

    [Fact]
    public void MissingDaysShortenTheWindowAndCurrentMonthIsExcluded()
    {
        SavingsHistory.Source[] sources =
        [
            new("earlier", new(2026, 6, 26), new(2026, 10, 30)),
            new("later", new(2026, 11, 1), new(2026, 12, 10))
        ];

        var window = Assert.IsType<SavingsHistory.Window>(SavingsHistory.SelectWindow(sources, new(2026, 12, 10), 24));
        Assert.Equal(1, window.MonthCount);
        Assert.Equal(new DateOnly(2026, 11, 1), window.From);
        Assert.Equal(new DateOnly(2026, 11, 30), window.To);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(24)]
    public void TheSelectedLengthEndsAtLastFullCoveredMonth(int months)
    {
        SavingsHistory.Source[] sources = [new("history", new(2024, 1, 1), new(2026, 11, 20))];

        var window = Assert.IsType<SavingsHistory.Window>(SavingsHistory.SelectWindow(sources, new(2026, 12, 1), months));
        Assert.Equal(months, window.MonthCount);
        Assert.Equal(new DateOnly(2026, 10, 1).AddMonths(1 - months), window.From);
        Assert.Equal(new DateOnly(2026, 10, 31), window.To);
    }

    [Fact]
    public void SuggestionsRankRecognizedFlexibleCategoriesByMonthlyPotential()
    {
        var suggestions = SavingsSuggestions.Build(
            [("Mieszkanie", 6000m), ("Żywność", 1200m), ("Restauracje", 450m),
             ("restauracje", 300m), ("Rozrywka", 600m), ("Subskrypcje", 30m), ("Kino", 20m)], 3);

        Assert.Equal(["Restauracje", "Rozrywka", "Subskrypcje"], suggestions.Select(item => item.Category));
        Assert.Equal([25m, 20m, 1m], suggestions.Select(item => item.Reduction));
    }
}
