namespace FamilyFinance.Core.NetWorth;

public static class NetWorthMath
{
    public static decimal NetWorth(decimal assets, decimal liabilities) => assets - liabilities;
}
