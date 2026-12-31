namespace FamilyFinance.Core.Budget;

public static class BudgetMath
{
    public const int MinimumProjectionDays = 7;

    public static decimal? Remaining(decimal? planned, decimal realized) =>
        planned is decimal limit ? limit - realized : null;

    public static decimal? ConsumedPercent(decimal? planned, decimal realized)
    {
        if (planned is not decimal limit || limit <= 0)
        {
            return null;
        }

        return Math.Round(realized / limit * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public static bool IsOverBudget(decimal? planned, decimal realized) =>
        planned is decimal limit && realized > limit;

    public static decimal? ProjectMonthEnd(
        decimal realized,
        DateOnly today,
        int year,
        int month)
    {
        if (today.Year != year || today.Month != month)
        {
            return today > new DateOnly(year, month, DateTime.DaysInMonth(year, month))
                ? realized
                : null;
        }

        if (today.Day < MinimumProjectionDays || realized <= 0)
        {
            return null;
        }

        var daysInMonth = DateTime.DaysInMonth(year, month);
        return Math.Round(realized / today.Day * daysInMonth, 2, MidpointRounding.AwayFromZero);
    }
}
