namespace FamilyFinance.Core.Closing;

public static class CoverageIntervalMerger
{
    public static bool CoversMonth(IEnumerable<(DateOnly Start, DateOnly End)> intervals, int year, int month)
    {
        var monthStart = new DateOnly(year, month, 1);
        var monthEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var ordered = intervals
            .Select(x => x.Start <= x.End ? (Start: x.Start, End: x.End) : (Start: x.End, End: x.Start))
            .Where(x => x.End >= monthStart && x.Start <= monthEnd)
            .Select(x => (Start: x.Start < monthStart ? monthStart : x.Start, End: x.End > monthEnd ? monthEnd : x.End))
            .OrderBy(x => x.Start)
            .ThenBy(x => x.End)
            .ToList();
        if (ordered.Count == 0)
        {
            return false;
        }

        var coveredUntil = monthStart.AddDays(-1);
        foreach (var interval in ordered)
        {
            if (interval.Start > coveredUntil.AddDays(1))
            {
                return false;
            }

            if (interval.End > coveredUntil)
            {
                coveredUntil = interval.End;
            }
        }

        return coveredUntil >= monthEnd;
    }
}
