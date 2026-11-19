using EasyExpenseTracker.Web.Models;
using EasyExpenseTracker.Web.Pages.Expenses;

namespace EasyExpenseTracker.UnitTests;

public class ExpenseSummaryTests
{
    [Theory]
    [InlineData(2024, 2, 29)]
    [InlineData(2025, 2, 28)]
    [InlineData(2026, 12, 31)]
    public void GetMonthBounds_ReturnsFirstAndLastDay(int year, int month, int last)
    {
        var (firstDay, lastDay) = IndexModel.GetMonthBounds(new DateOnly(year, month, 15));

        Assert.Equal(new DateOnly(year, month, 1), firstDay);
        Assert.Equal(new DateOnly(year, month, last), lastDay);
    }

    [Fact]
    public void Summary_AddsExpensesAndOrdersCategoriesByAmount()
    {
        var summary = new ExpenseSummary(
        [
            new Expense { Amount = 5m, Category = ExpenseCategory.Transport },
            new Expense { Amount = 12.50m, Category = ExpenseCategory.Food },
            new Expense { Amount = 18m, Category = ExpenseCategory.Food }
        ]);

        Assert.Equal(35.50m, summary.Total);
        Assert.Collection(summary.TotalsByCategory,
            food => Assert.Equal(new ExpenseSummary.CategoryTotal(ExpenseCategory.Food, 30.50m), food),
            transport => Assert.Equal(new ExpenseSummary.CategoryTotal(ExpenseCategory.Transport, 5m), transport));
    }

    [Fact]
    public void Summary_ReturnsZeroForAnEmptyList()
    {
        var summary = new ExpenseSummary([]);

        Assert.Equal(0m, summary.Total);
        Assert.Empty(summary.TotalsByCategory);
    }
}
