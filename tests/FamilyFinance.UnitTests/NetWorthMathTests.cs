using FamilyFinance.Core.NetWorth;

namespace FamilyFinance.UnitTests;

public sealed class NetWorthMathTests
{
    [Fact]
    public void Net_worth_is_assets_minus_liabilities()
    {
        Assert.Equal(70m, NetWorthMath.NetWorth(100m, 30m));
        Assert.Equal(-20m, NetWorthMath.NetWorth(10m, 30m));
    }
}
