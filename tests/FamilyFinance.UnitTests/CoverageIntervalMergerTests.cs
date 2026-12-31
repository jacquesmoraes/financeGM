using FamilyFinance.Core.Closing;

namespace FamilyFinance.UnitTests;

public sealed class CoverageIntervalMergerTests
{
    [Fact]
    public void Complementary_intervals_cover_the_month_without_gaps()
    {
        Assert.True(CoverageIntervalMerger.CoversMonth(
            [(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 15)), (new DateOnly(2026, 1, 16), new DateOnly(2026, 1, 31))],
            2026,
            1));
    }

    [Fact]
    public void A_gap_inside_the_month_does_not_cover_it()
    {
        Assert.False(CoverageIntervalMerger.CoversMonth(
            [(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 15)), (new DateOnly(2026, 1, 17), new DateOnly(2026, 1, 31))],
            2026,
            1));
    }

    [Fact]
    public void A_single_day_does_not_cover_the_month()
    {
        Assert.False(CoverageIntervalMerger.CoversMonth(
            [(new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 15))],
            2026,
            1));
    }
}
