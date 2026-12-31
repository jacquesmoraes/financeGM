using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class MonthlyCoverageConfirmation
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public string SourceKey { get; set; } = string.Empty;
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public FinancialDocumentType DocumentType { get; set; }
    public CoverageConfirmationKind Kind { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid ConfirmedByUserId { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
    public Guid? ImportedDocumentId { get; set; }
}
