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

    [Fact]
    public void Internal_redemption_to_cash_does_not_create_a_fictional_loss()
    {
        Assert.Equal(0m, InvestmentMath.Gain(120m, 120m, 0m));
        Assert.Equal(0m, InvestmentMath.PeriodReturnPercent(120m, 120m, 0m));
    }
}
