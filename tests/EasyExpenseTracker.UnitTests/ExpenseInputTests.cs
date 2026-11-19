using EasyExpenseTracker.Web.Pages.Expenses;

using Xunit;

namespace EasyExpenseTracker.UnitTests;

public class ExpenseInputTests
{
    [Theory]
    [InlineData("12,50", 1250L)]
    [InlineData("12.50", 1250L)]
    [InlineData(" 12,50 ", 1250L)]
    [InlineData("0,01", 1L)]
    [InlineData("9999999999,99", 999_999_999_999L)]
    public void TryGetAmount_AcceptsValidAmounts(string text, long expectedCents)
    {
        var input = new ExpenseInput { Amount = text };

        bool accepted = input.TryGetAmount(out decimal amount);

        Assert.True(accepted);
        Assert.Equal(expectedCents / 100m, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("12,345")]
    [InlineData("1,234.56")]
    [InlineData("10000000000")]
    public void TryGetAmount_RejectsInvalidAmounts(string text)
    {
        var input = new ExpenseInput { Amount = text };

        Assert.False(input.TryGetAmount(out _));
    }
}
