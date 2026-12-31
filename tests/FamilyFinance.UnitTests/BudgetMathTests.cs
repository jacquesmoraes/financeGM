using FamilyFinance.Core.Budget;

namespace FamilyFinance.UnitTests;

public sealed class BudgetMathTests
{
    [Fact]
    public void Remaining_and_percent_require_a_planned_limit()
    {
        Assert.Null(BudgetMath.Remaining(null, 80m));
        Assert.Null(BudgetMath.ConsumedPercent(null, 80m));
        Assert.Equal(20m, BudgetMath.Remaining(100m, 80m));
        Assert.Equal(80.0m, BudgetMath.ConsumedPercent(100m, 80m));
        Assert.True(BudgetMath.IsOverBudget(100m, 120m));
        Assert.False(BudgetMath.IsOverBudget(null, 120m));
    }

    [Fact]
    public void Projection_waits_for_enough_days_and_realized_expense()
    {
        Assert.Null(BudgetMath.ProjectMonthEnd(100m, new DateOnly(2026, 1, 5), 2026, 1));
        Assert.Null(BudgetMath.ProjectMonthEnd(0m, new DateOnly(2026, 1, 10), 2026, 1));
        Assert.Equal(310m, BudgetMath.ProjectMonthEnd(100m, new DateOnly(2026, 1, 10), 2026, 1));
        Assert.Equal(90m, BudgetMath.ProjectMonthEnd(90m, new DateOnly(2026, 2, 1), 2026, 1));
        Assert.Null(BudgetMath.ProjectMonthEnd(90m, new DateOnly(2025, 12, 20), 2026, 1));
    }
}
