namespace FamilyFinance.Core.Reporting;

public readonly record struct PeriodRange(DateOnly From, DateOnly To)
{
    public static PeriodRange Resolve(int? year, int? month, DateOnly? from, DateOnly? to, DateOnly today)
    {
        if (from is DateOnly start && to is DateOnly end)
        {
            return start <= end ? new PeriodRange(start, end) : new PeriodRange(end, start);
        }

        if (year is int selectedYear && month is int selectedMonth)
        {
            var first = new DateOnly(selectedYear, selectedMonth, 1);
            return new PeriodRange(first, first.AddMonths(1).AddDays(-1));
        }

        if (year is int onlyYear)
        {
            return new PeriodRange(new DateOnly(onlyYear, 1, 1), new DateOnly(onlyYear, 12, 31));
        }

        var current = new DateOnly(today.Year, today.Month, 1);
        return new PeriodRange(current, current.AddMonths(1).AddDays(-1));
    }

    public bool IsSingleFullMonth => From.Day == 1 && To == From.AddMonths(1).AddDays(-1);

    public bool CoversWholeMonths =>
        From.Day == 1 && To == new DateOnly(To.Year, To.Month, DateTime.DaysInMonth(To.Year, To.Month));

    public string FromCompetence => $"{From:yyyy-MM}";

    public string ToCompetence => $"{To:yyyy-MM}";

    public PeriodRange Previous()
    {
        if (IsSingleFullMonth)
        {
            var previousStart = From.AddMonths(-1);
            return new PeriodRange(previousStart, previousStart.AddMonths(1).AddDays(-1));
        }

        var length = To.DayNumber - From.DayNumber + 1;
        var previousTo = From.AddDays(-1);
        return new PeriodRange(previousTo.AddDays(1 - length), previousTo);
    }

    public IReadOnlyList<(int Year, int Month)> MonthsCovered()
    {
        var months = new List<(int Year, int Month)>();
        var cursor = new DateOnly(From.Year, From.Month, 1);
        var last = new DateOnly(To.Year, To.Month, 1);
        while (cursor <= last)
        {
            months.Add((cursor.Year, cursor.Month));
            cursor = cursor.AddMonths(1);
        }

        return months;
    }
}
