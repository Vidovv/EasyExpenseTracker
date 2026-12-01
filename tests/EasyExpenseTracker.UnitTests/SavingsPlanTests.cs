using EasyExpenseTracker.Web.Models;

namespace EasyExpenseTracker.UnitTests;

public sealed class SavingsPlanTests
{
    [Fact]
    public void MonthlyAmounts_UseRecurringSurplusAndRespectReserve()
    {
        var plan = new SavingsPlan(1300m, 800m, 300m, 200m, 100m);

        Assert.Equal(500m, plan.RecurringSurplus);
        Assert.Equal(300m, plan.BaseMonthlyAmount);
        Assert.Equal(400m, plan.AdjustedMonthlyAmount);
    }

    [Fact]
    public void Deficit_LeavesZeroAvailableUntilSpendingCutCoversIt()
    {
        var plan = new SavingsPlan(-50m, -50m, 0m, 100m, 200m);

        Assert.Equal(0m, plan.BaseMonthlyAmount);
        Assert.Equal(50m, plan.AdjustedMonthlyAmount);
        Assert.Null(SavingsPlan.MonthsToGoal(1200m, plan.BaseMonthlyAmount));
    }

    [Fact]
    public void Projection_RoundsUpAndUsesOnlyMonthlyPaymentsBeforeDeadline()
    {
        var today = new DateOnly(2026, 12, 1);
        var deadline = new DateOnly(2027, 4, 17);
        var months = SavingsPlan.MonthsToGoal(1200m, 350m);

        Assert.Equal(4m, months);
        Assert.Equal(new DateOnly(2027, 4, 1), SavingsPlan.EstimateDate(today, months));
        Assert.Equal(300m, SavingsPlan.RequiredMonthlyAmount(1200m, today, deadline));
        Assert.Null(SavingsPlan.RequiredMonthlyAmount(1200m, today, today.AddDays(10)));
        Assert.Null(SavingsPlan.EstimateDate(today, 1000000m));
    }
}
