namespace FamilyFinance.Core.Entities;

public class InvoicePaymentAllocation
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid TransactionId { get; set; }
    public Guid InvoiceId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
