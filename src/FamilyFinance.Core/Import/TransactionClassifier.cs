using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Import;

public static class TransactionClassifier
{
    public static (TransactionKind Kind, CashDirection Direction, decimal AbsoluteAmount) Classify(
        decimal signedAmount,
        string? ofxType = null,
        FinancialDocumentType documentType = FinancialDocumentType.Unknown)
    {
        var direction = signedAmount >= 0 ? CashDirection.Inflow : CashDirection.Outflow;
        var amount = Math.Abs(signedAmount);
        var type = ofxType?.Trim().ToUpperInvariant();

        var kind = documentType == FinancialDocumentType.CreditCardInvoice
            ? ClassifyInvoice(signedAmount, type)
            : ClassifyStatement(signedAmount, type);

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

    private static TransactionKind ClassifyInvoice(decimal signedAmount, string? type)
    {
        if (type is "FEE" or "SRVCHG")
        {
            return TransactionKind.Fee;
        }

        return signedAmount < 0 ? TransactionKind.Expense : TransactionKind.InvoicePayment;
    }

    private static TransactionKind ClassifyStatement(decimal signedAmount, string? type) =>
        type switch
        {
            "XFER" => TransactionKind.Transfer,
            "PAYMENT" => TransactionKind.InvoicePayment,
            "FEE" or "SRVCHG" => TransactionKind.Fee,
            "CREDIT" or "DEP" or "DIRECTDEP" => TransactionKind.Income,
            "DEBIT" or "ATM" or "POS" or "CHECK" => TransactionKind.Expense,
            _ => signedAmount < 0 ? TransactionKind.Expense : TransactionKind.Income
        };
}
