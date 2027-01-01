using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Closing;

public static class InvoiceCoverage
{
    public static bool TotalIsChecked(
        decimal? declaredTotal,
        decimal charges,
        decimal credits,
        decimal? previousDeclaredTotal,
        decimal? previousBalance,
        bool documentComplete)
    {
        if (!documentComplete || declaredTotal is not decimal declared)
        {
            return false;
        }

        var total = Round(Math.Abs(declared));
        var currentCharges = Round(charges);
        var currentCredits = Round(credits);
        if (previousBalance is decimal previous)
        {
            return Round(previous - currentCredits + currentCharges) == total;
        }

        if (currentCharges != total)
        {
            return false;
        }

        return previousDeclaredTotal is not decimal previousTotal
            || currentCredits >= Round(Math.Abs(previousTotal));
    }

    public static decimal Charges(IEnumerable<(TransactionKind Kind, CashDirection Direction, decimal Amount)> lines)
        => Round(lines.Sum(line => line.Kind switch
        {
            TransactionKind.Expense or TransactionKind.Fee => line.Amount,
            TransactionKind.Refund => -line.Amount,
            _ when line.Direction == CashDirection.Outflow && line.Kind == TransactionKind.Other => line.Amount,
            _ => 0m
        }));

    public static decimal Credits(IEnumerable<(TransactionKind Kind, CashDirection Direction, decimal Amount)> lines)
        => Round(lines.Where(line =>
                line.Direction == CashDirection.Inflow
                && line.Kind is TransactionKind.InvoicePayment or TransactionKind.Other)
            .Sum(line => line.Amount));

    public static decimal Round(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
