using FamilyFinance.Core.Closing;

namespace FamilyFinance.UnitTests;

public sealed class MonthlyCloseRulesTests
{
    [Fact]
    public void Month_with_transactions_but_missing_documents_cannot_close()
    {
        var readiness = new MonthlyCloseReadiness(2, 1, 0, 0, 0, 0, 0, 12, 12);
        Assert.False(MonthlyCloseRules.CanClose(readiness));
        Assert.Equal("O mês só pode ser fechado depois que os documentos esperados forem conferidos.", MonthlyCloseRules.BlockReason(readiness));
        Assert.Equal(50.0m, MonthlyCloseRules.CoveragePercent(readiness));
    }

    [Fact]
    public void Month_closes_only_when_documents_and_quality_are_complete()
    {
        var readiness = new MonthlyCloseReadiness(2, 2, 0, 0, 0, 0, 0, 8, 8);
        Assert.True(MonthlyCloseRules.CanClose(readiness));
        Assert.Null(MonthlyCloseRules.BlockReason(readiness));
        Assert.Equal(100.0m, MonthlyCloseRules.CategorizedPercent(readiness));
    }

    [Fact]
    public void Categorized_percent_ignores_transactions_that_do_not_need_a_category()
    {
        var readiness = new MonthlyCloseReadiness(2, 2, 0, 0, 0, 0, 0, 10, 8, 8);
        Assert.Equal(100.0m, MonthlyCloseRules.CategorizedPercent(readiness));
    }
}
