namespace FamilyFinance.Core.Goals;

public static class GoalMath
{
    public static decimal? CeilingProgressPercent(decimal? target, decimal realized)
    {
        if (target is not decimal limit || limit <= 0)
        {
            return null;
        }

        if (realized <= 0)
        {
            return 0m;
        }

        return Math.Round(Math.Min(realized, limit) / limit * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public static decimal? FloorProgressPercent(decimal? target, decimal realized)
    {
        if (target is not decimal goal || goal <= 0)
        {
            return null;
        }

        return Math.Round(Math.Min(realized, goal) / goal * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public static decimal? PayoffProgressPercent(decimal? original, decimal current)
    {
        if (current <= 0)
        {
            return 100m;
        }

        if (original is not decimal start || start <= 0)
        {
            return null;
        }

        var paid = Math.Max(0m, start - current);
        return Math.Round(Math.Min(paid, start) / start * 100m, 1, MidpointRounding.AwayFromZero);
    }
}
