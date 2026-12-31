using FamilyFinance.Core.Investments;

namespace FamilyFinance.UnitTests;

public sealed class InvestmentMathTests
{
    [Fact]
    public void Return_does_not_treat_contribution_as_profit()
    {
        Assert.Equal(10m, InvestmentMath.Gain(100m, 160m, 50m));
        Assert.Equal(6.7m, InvestmentMath.PeriodReturnPercent(100m, 160m, 50m));
        Assert.Null(InvestmentMath.PeriodReturnPercent(0m, 50m, 0m));
    }
}
