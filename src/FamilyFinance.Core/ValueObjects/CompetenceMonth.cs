namespace FamilyFinance.Core.ValueObjects;

public readonly record struct CompetenceMonth
{
    public int Year { get; }
    public int Month { get; }

    public CompetenceMonth(int year, int month)
    {
        if (year is < 2000 or > 2100)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        Year = year;
        Month = month;
    }

    public static CompetenceMonth From(DateOnly date) => new(date.Year, date.Month);

    public override string ToString() => $"{Year:D4}-{Month:D2}";
}
