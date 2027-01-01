using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class Transaction
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public Guid? HolderUserId { get; set; }
    public string? ExternalId { get; set; }
    public DateOnly TransactionDate { get; set; }
    public DateOnly? PostedDate { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public string OriginalDescription { get; set; } = string.Empty;
    public string NormalizedDescription { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "BRL";
    public TransactionKind Kind { get; set; }
    public TransactionKind OriginalKind { get; set; }
    public bool ManualKind { get; set; }
    public CashDirection Direction { get; set; }
    public int? InstallmentNumber { get; set; }
    public int? InstallmentTotal { get; set; }
    public Guid? ImportedDocumentId { get; set; }
    public Guid? ImportRecordId { get; set; }
    public int? SourcePage { get; set; }
    public Guid? ImportBatchId { get; set; }
    public Guid? SettledInvoiceId { get; set; }
    public ReviewStatus ReviewStatus { get; set; } = ReviewStatus.Pending;
    public Guid? CategoryId { get; set; }
    public decimal? CategoryConfidence { get; set; }
    public CategorizationSource CategorizationSource { get; set; } = CategorizationSource.None;
    public string Fingerprint { get; set; } = string.Empty;
    public bool IsReversed { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }
    public bool IsManual { get; set; }
    public string? UserNote { get; set; }
    public bool AwaitingStatement { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
}
