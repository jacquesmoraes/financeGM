using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Import;

public static class TransactionClassifier
{
    public static (TransactionKind Kind, CashDirection Direction, decimal AbsoluteAmount) Classify(
        decimal signedAmount,
        string? ofxType = null)
    {
        var direction = signedAmount >= 0 ? CashDirection.Inflow : CashDirection.Outflow;
        var amount = Math.Abs(signedAmount);
        var type = ofxType?.Trim().ToUpperInvariant();

        var kind = type switch
        {
            "XFER" => TransactionKind.Transfer,
            "PAYMENT" => TransactionKind.InvoicePayment,
            "FEE" or "SRVCHG" => TransactionKind.Fee,
            "CREDIT" or "DEP" or "DIRECTDEP" => TransactionKind.Income,
            "DEBIT" or "ATM" or "POS" or "CHECK" => TransactionKind.Expense,
            _ => direction == CashDirection.Inflow ? TransactionKind.Income : TransactionKind.Expense
        };

        if (kind is TransactionKind.Income)
        {
            direction = CashDirection.Inflow;
        }
        else if (kind is TransactionKind.Expense or TransactionKind.Fee)
        {
            direction = CashDirection.Outflow;
        }

        return (kind, direction, amount);
    }
}
