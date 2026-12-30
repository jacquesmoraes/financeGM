using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;

namespace FamilyFinance.UnitTests;

public sealed class ExternalContributionCalculatorTests
{
    [Fact]
    public void Reconciled_transfer_from_checking_counts_once_as_gross_contribution()
    {
        var checkingId = Guid.NewGuid();
        var investmentId = Guid.NewGuid();
        var outflow = Movement(checkingId, AccountKind.Checking, TransactionKind.Transfer, CashDirection.Outflow, 300m, "PIX ENVIADO");
        var inflow = Movement(investmentId, AccountKind.Investment, TransactionKind.Transfer, CashDirection.Inflow, 300m, "TED RECEBIDA");

        var result = ExternalContributionCalculator.Calculate(
            [outflow, inflow],
            [Link(outflow.Id, inflow.Id, 300m)]);

        Assert.Equal(300m, result.Gross);
        Assert.Equal(0m, result.ExternalRedemptions);
        Assert.Equal(300m, result.Net);
        Assert.False(result.IsPartial);
    }

    [Fact]
    public void Application_redemption_yield_and_reinvestment_are_not_external_contributions()
    {
        var investmentId = Guid.NewGuid();
        var result = ExternalContributionCalculator.Calculate(
        [
            Movement(investmentId, AccountKind.Investment, TransactionKind.Investment, CashDirection.Outflow, 80m, "APLICACAO"),
            Movement(investmentId, AccountKind.Investment, TransactionKind.Investment, CashDirection.Inflow, 50m, "RESGATE"),
            Movement(investmentId, AccountKind.Investment, TransactionKind.Income, CashDirection.Inflow, 4m, "RENDIMENTO")
        ],
        []);

        Assert.Equal(0m, result.Gross);
        Assert.Equal(0m, result.ExternalRedemptions);
        Assert.Equal(0m, result.Net);
        Assert.False(result.IsPartial);
    }

    [Fact]
    public void Transfer_between_investment_accounts_is_not_a_new_contribution()
    {
        var leftId = Guid.NewGuid();
        var rightId = Guid.NewGuid();
        var outflow = Movement(leftId, AccountKind.Investment, TransactionKind.Transfer, CashDirection.Outflow, 120m, "TED ENVIADA");
        var inflow = Movement(rightId, AccountKind.Investment, TransactionKind.Transfer, CashDirection.Inflow, 120m, "TED RECEBIDA");

        var result = ExternalContributionCalculator.Calculate(
            [outflow, inflow],
            [Link(outflow.Id, inflow.Id, 120m)]);

        Assert.Equal(0m, result.Gross);
        Assert.Equal(0m, result.Net);
        Assert.False(result.IsPartial);
    }

    [Fact]
    public void Reconciled_redemption_to_checking_reduces_net_contributions()
    {
        var checkingId = Guid.NewGuid();
        var investmentId = Guid.NewGuid();
        var outflow = Movement(investmentId, AccountKind.Investment, TransactionKind.Transfer, CashDirection.Outflow, 90m, "TED ENVIADA");
        var inflow = Movement(checkingId, AccountKind.Checking, TransactionKind.Transfer, CashDirection.Inflow, 90m, "TED RECEBIDA");

        var result = ExternalContributionCalculator.Calculate(
            [outflow, inflow],
            [Link(outflow.Id, inflow.Id, 90m)]);

        Assert.Equal(0m, result.Gross);
        Assert.Equal(90m, result.ExternalRedemptions);
        Assert.Equal(-90m, result.Net);
    }

    [Fact]
    public void Manual_investment_on_checking_counts_without_double_counting_a_pair()
    {
        var checking = Movement(Guid.NewGuid(), AccountKind.Checking, TransactionKind.Investment, CashDirection.Outflow, 200m, "TRANSFERENCIA CORRETORA");
        var result = ExternalContributionCalculator.Calculate([checking], []);

        Assert.Equal(200m, result.Gross);
        Assert.Equal(200m, result.Net);
        Assert.False(result.IsPartial);
    }

    [Fact]
    public void Unreconciled_investment_inflow_marks_the_indicator_partial()
    {
        var inflow = Movement(Guid.NewGuid(), AccountKind.Investment, TransactionKind.Investment, CashDirection.Inflow, 150m, "TED RECEBIDA");
        var result = ExternalContributionCalculator.Calculate([inflow], []);

        Assert.Equal(0m, result.Gross);
        Assert.True(result.IsPartial);
        Assert.Equal(1, result.PendingCount);
        Assert.Contains(inflow.Id, result.PendingIds);
    }

    [Fact]
    public void Partial_reconciliation_counts_only_the_linked_amount()
    {
        var checkingId = Guid.NewGuid();
        var investmentId = Guid.NewGuid();
        var outflow = Movement(checkingId, AccountKind.Checking, TransactionKind.Other, CashDirection.Outflow, 300m, "PIX ENVIADO", ReviewStatus.Pending);
        var inflow = Movement(investmentId, AccountKind.Investment, TransactionKind.Investment, CashDirection.Inflow, 200m, "TED RECEBIDA");

        var result = ExternalContributionCalculator.Calculate(
            [outflow, inflow],
            [Link(outflow.Id, inflow.Id, 200m)]);

        Assert.Equal(200m, result.Gross);
        Assert.False(result.IsPartial);
    }

    private static ContributionMovement Movement(
        Guid accountId,
        AccountKind accountKind,
        TransactionKind kind,
        CashDirection direction,
        decimal amount,
        string description,
        ReviewStatus review = ReviewStatus.Confirmed)
        => new(Guid.NewGuid(), amount, kind, direction, accountId, accountKind, review, description, false);

    private static ContributionLink Link(Guid leftId, Guid rightId, decimal amount)
        => new(leftId, rightId, ReconciliationKind.InternalTransfer, ReconciliationStatus.Confirmed, amount);
}
