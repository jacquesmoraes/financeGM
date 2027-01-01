using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class ImportRecord
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ImportedDocumentId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public string? ExternalId { get; set; }
    public DateOnly? TransactionDate { get; set; }
    public DateOnly? PostedDate { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public string OriginalDescription { get; set; } = string.Empty;
    public string NormalizedDescription { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public string Currency { get; set; } = "BRL";
    public TransactionKind Kind { get; set; } = TransactionKind.Other;
    public TransactionKind OriginalKind { get; set; } = TransactionKind.Other;
    public CashDirection Direction { get; set; } = CashDirection.Outflow;
    public int? InstallmentNumber { get; set; }
    public int? InstallmentTotal { get; set; }
    public int? SourcePage { get; set; }
    public ImportRecordStatus Status { get; set; } = ImportRecordStatus.Ready;
    public string? Inconsistency { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public bool IncludeOnConfirm { get; set; } = true;
    public string? OmitReason { get; set; }
    public DuplicateReviewDecision DuplicateReviewDecision { get; set; } = DuplicateReviewDecision.None;
    public Guid? MatchedManualTransactionId { get; set; }
    public ManualMatchDecision ManualMatchDecision { get; set; } = ManualMatchDecision.None;
    public Guid? CategoryId { get; set; }
    public decimal? CategoryConfidence { get; set; }
    public CategorizationSource CategorizationSource { get; set; } = CategorizationSource.None;
    public bool NeedsCategoryReview { get; set; }
    public string? AssetClass { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? AppliedAmount { get; set; }
    public decimal? NetAmount { get; set; }
    public decimal? AllocationPercent { get; set; }

    public ImportedDocument ImportedDocument { get; set; } = null!;
}
