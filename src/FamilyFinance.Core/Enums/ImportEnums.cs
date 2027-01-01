namespace FamilyFinance.Core.Enums;

public enum DocumentFormat
{
    Pdf = 1,
    Ofx = 2,
    Csv = 3,
    Xlsx = 4
}

public enum FinancialDocumentType
{
    Unknown = 0,
    BankStatement = 1,
    CreditCardInvoice = 2,
    InvestmentMovements = 3,
    InvestmentPosition = 4
}

public enum ImportBatchStatus
{
    Preview = 1,
    Confirmed = 2,
    Cancelled = 3,
    Reversed = 4
}

public enum ImportRecordStatus
{
    Ready = 1,
    DuplicateSuspect = 2,
    Invalid = 3,
    NeedsMapping = 4,
    Confirmed = 5,
    Skipped = 6
}

public enum ManualMatchDecision
{
    None = 0,
    Accepted = 1,
    Rejected = 2
}

public enum TransactionKind
{
    Income = 1,
    Expense = 2,
    Transfer = 3,
    InvoicePayment = 4,
    Investment = 5,
    Refund = 6,
    Fee = 7,
    Other = 8
}

public enum CashDirection
{
    Inflow = 1,
    Outflow = 2
}

public enum ReviewStatus
{
    Pending = 1,
    Confirmed = 2
}

public enum BalanceValidationStatus
{
    NotProvided = 0,
    DeclaredOnly = 1,
    Matched = 2,
    Divergent = 3
}
