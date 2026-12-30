using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class CreditCardInvoice
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid CreditCardId { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public DateOnly? ClosingDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal? DeclaredTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal? PreviousBalance { get; set; }
    public Guid? SourceDocumentId { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Open;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public CreditCard CreditCard { get; set; } = null!;
}
