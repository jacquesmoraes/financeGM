using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class MonthlyExpectedSource
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public string SourceKey { get; set; } = string.Empty;
    public Guid InstitutionId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public string TargetName { get; set; } = string.Empty;
    public FinancialDocumentType DocumentType { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
