using FamilyFinance.Core.Closing;

namespace FamilyFinance.UnitTests;

public sealed class FinancialValidityTests
{
    [Fact]
    public void Informed_start_keeps_the_source_out_of_earlier_months()
    {
        var updated = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.False(FinancialValidity.AppliesToMonth("2026-01", "2026-03", null, true, updated));
        Assert.True(FinancialValidity.AppliesToMonth("2026-03", "2026-03", null, true, updated));
    }

    [Fact]
    public void Registration_month_does_not_hide_an_uninformed_active_source()
    {
        var updated = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.True(FinancialValidity.AppliesToMonth("2026-01", null, null, true, updated));
    }

    [Fact]
    public void Informed_end_keeps_the_source_after_deactivation_only_until_that_month()
    {
        var updated = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        Assert.True(FinancialValidity.AppliesToMonth("2026-01", null, "2026-01", false, updated));
        Assert.False(FinancialValidity.AppliesToMonth("2026-02", null, "2026-01", false, updated));
    }
}
