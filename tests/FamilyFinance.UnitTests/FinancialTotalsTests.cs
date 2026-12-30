using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;

namespace FamilyFinance.UnitTests;

public sealed class FinancialTotalsTests
{
    [Fact]
    public void Income_expenses_and_contributions_ignore_transfers_and_invoice_payments()
    {
        var items = new[]
        {
            Slice(TransactionKind.Income, CashDirection.Inflow, 1000m),
            Slice(TransactionKind.Expense, CashDirection.Outflow, 10.50m),
            Slice(TransactionKind.Fee, CashDirection.Outflow, 2m),
            Slice(TransactionKind.Refund, CashDirection.Inflow, 1.50m),
            Slice(TransactionKind.InvoicePayment, CashDirection.Outflow, 200m),
            Slice(TransactionKind.Transfer, CashDirection.Outflow, 50m),
            Slice(TransactionKind.Investment, CashDirection.Outflow, 80m),
            Slice(TransactionKind.Investment, CashDirection.Inflow, 20m)
        };

        Assert.Equal(1000m, FinancialTotals.Income(items));
        Assert.Equal(11.00m, FinancialTotals.Expenses(items));
        Assert.Equal(60m, FinancialTotals.Contributions(items));
        Assert.Equal(0m, FinancialTotals.CardExpenses(items));
    }

    [Fact]
    public void Card_expenses_use_only_card_movements()
    {
        var items = new[]
        {
            Slice(TransactionKind.Expense, CashDirection.Outflow, 10.50m, card: true),
            Slice(TransactionKind.InvoicePayment, CashDirection.Inflow, 10.50m, card: true),
            Slice(TransactionKind.Expense, CashDirection.Outflow, 4m)
        };

        Assert.Equal(10.50m, FinancialTotals.CardExpenses(items));
        Assert.Equal(14.50m, FinancialTotals.Expenses(items));
    }

    [Fact]
    public void Account_cash_movement_ignores_card_purchases()
    {
        var items = new[]
        {
            Slice(TransactionKind.Income, CashDirection.Inflow, 1000m),
            Slice(TransactionKind.Expense, CashDirection.Outflow, 10.50m),
            Slice(TransactionKind.InvoicePayment, CashDirection.Outflow, 200m),
            Slice(TransactionKind.Expense, CashDirection.Outflow, 40m, card: true)
        };

        Assert.Equal(1000m, FinancialTotals.AccountCashInflow(items));
        Assert.Equal(210.50m, FinancialTotals.AccountCashOutflow(items));
        Assert.Equal(789.50m, FinancialTotals.AccountCashMovement(items));
    }

    [Fact]
    public void Full_month_period_exposes_competence_keys()
    {
        var january = PeriodRange.Resolve(2026, 1, null, null, new DateOnly(2026, 12, 29));
        Assert.True(january.IsSingleFullMonth);
        Assert.True(january.CoversWholeMonths);
        Assert.Equal("2026-01", january.FromCompetence);
        Assert.Equal("2026-01", january.ToCompetence);

        var partial = PeriodRange.Resolve(null, null, new DateOnly(2026, 1, 10), new DateOnly(2026, 1, 20), new DateOnly(2026, 12, 29));
        Assert.False(partial.IsSingleFullMonth);
        Assert.False(partial.CoversWholeMonths);
    }

    [Fact]
    public void Period_defaults_to_current_month_and_compares_previous_month()
    {
        var today = new DateOnly(2026, 12, 29);
        var current = PeriodRange.Resolve(null, null, null, null, today);
        Assert.Equal(new DateOnly(2026, 12, 1), current.From);
        Assert.Equal(new DateOnly(2026, 12, 31), current.To);

        var previous = current.Previous();
        Assert.Equal(new DateOnly(2026, 11, 1), previous.From);
        Assert.Equal(new DateOnly(2026, 11, 30), previous.To);
    }

    private static MovementSlice Slice(
        TransactionKind kind,
        CashDirection direction,
        decimal amount,
        bool card = false) =>
        new(new DateOnly(2026, 1, 15), "2026-01", amount, kind, direction, card ? null : Guid.NewGuid(), card ? Guid.NewGuid() : null, null);
}
