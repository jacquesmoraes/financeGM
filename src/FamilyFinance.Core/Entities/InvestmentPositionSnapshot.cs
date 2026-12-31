using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class InvestmentPositionSnapshot
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AccountId { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public Guid? ImportedDocumentId { get; set; }
    public Guid? ImportBatchId { get; set; }
    public bool IsCurrent { get; set; } = true;
    public Guid? ReplacedSnapshotId { get; set; }
    public Guid? ReplacedBySnapshotId { get; set; }
    public bool IsReversed { get; set; }
    public PositionCompleteness Completeness { get; set; } = PositionCompleteness.Complete;
    public DateTimeOffset? CompletenessValidatedAt { get; set; }
    public Guid? CompletenessValidatedByUserId { get; set; }
    public string? CompletenessValidationReason { get; set; }
    public string? CompletenessValidationEvidence { get; set; }
    public Guid? CompletenessEvidenceDocumentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<InvestmentPosition> Positions { get; set; } = new List<InvestmentPosition>();
}
