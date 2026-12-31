namespace FamilyFinance.Core.Investments;

public static class InvestmentMath
{
    public static decimal Gain(decimal startValue, decimal endValue, decimal netExternalContributions) =>
        endValue - startValue - netExternalContributions;

    public static decimal? PeriodReturnPercent(decimal startValue, decimal endValue, decimal netExternalContributions)
    {
        var basis = startValue + Math.Max(netExternalContributions, 0m);
        if (basis <= 0)
        {
            return null;
        }

        return Math.Round(Gain(startValue, endValue, netExternalContributions) / basis * 100m, 1, MidpointRounding.AwayFromZero);
    }
}
