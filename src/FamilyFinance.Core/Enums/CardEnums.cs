namespace FamilyFinance.Core.Enums;

public enum InvoiceStatus
{
    Open = 1,
    Closed = 2,
    Paid = 3,
    PartiallyPaid = 4,
    Overdue = 5
}

public enum InstallmentStatus
{
    Projected = 1,
    Posted = 2,
    Cancelled = 3
}
