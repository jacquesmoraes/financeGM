using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Reporting;

public sealed record MovementSlice(
    DateOnly Date,
    string CompetenceMonth,
    decimal Amount,
    TransactionKind Kind,
    CashDirection Direction,
    Guid? AccountId,
    Guid? CreditCardId,
    Guid? CategoryId);

public static class FinancialTotals
{
    public static bool IsIncome(TransactionKind kind) => kind == TransactionKind.Income;

    public static bool IsExpense(TransactionKind kind) =>
        kind is TransactionKind.Expense or TransactionKind.Fee or TransactionKind.Refund;

    public static bool IsContribution(TransactionKind kind, CashDirection direction) =>
        kind == TransactionKind.Investment && direction == CashDirection.Outflow;

    public static bool IsInvestmentRedemption(TransactionKind kind, CashDirection direction) =>
        kind == TransactionKind.Investment && direction == CashDirection.Inflow;

    public static decimal SignedExpense(TransactionKind kind, decimal amount) => kind switch
    {
        TransactionKind.Expense or TransactionKind.Fee => amount,
        TransactionKind.Refund => -amount,
        _ => 0m
    };

    public static decimal Income(IEnumerable<MovementSlice> items) =>
        items.Where(x => IsIncome(x.Kind)).Sum(x => x.Amount);

    public static decimal Expenses(IEnumerable<MovementSlice> items) =>
        items.Sum(x => SignedExpense(x.Kind, x.Amount));

    public static decimal Contributions(IEnumerable<MovementSlice> items) =>
        items.Where(x => IsContribution(x.Kind, x.Direction)).Sum(x => x.Amount)
        - items.Where(x => IsInvestmentRedemption(x.Kind, x.Direction)).Sum(x => x.Amount);

    public static decimal CardExpenses(IEnumerable<MovementSlice> items) =>
        items.Where(x => x.CreditCardId is not null).Sum(x => SignedExpense(x.Kind, x.Amount));

    public static decimal AccountCashInflow(IEnumerable<MovementSlice> items) =>
        items.Where(x => x.AccountId is not null && x.Direction == CashDirection.Inflow).Sum(x => x.Amount);

    public static decimal AccountCashOutflow(IEnumerable<MovementSlice> items) =>
        items.Where(x => x.AccountId is not null && x.Direction == CashDirection.Outflow).Sum(x => x.Amount);

    public static decimal AccountCashMovement(IEnumerable<MovementSlice> items) =>
        AccountCashInflow(items) - AccountCashOutflow(items);
}
