namespace FamilyFinance.Core.Entities;

public class InvestmentPosition
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AssetId { get; set; }
    public Guid AccountId { get; set; }
    public Guid? SnapshotId { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? AppliedAmount { get; set; }
    public decimal MarketValue { get; set; }
    public decimal? NetAmount { get; set; }
    public decimal? AllocationPercent { get; set; }
    public Guid? ImportedDocumentId { get; set; }
    public Guid? ImportRecordId { get; set; }
    public Guid? ImportBatchId { get; set; }
    public bool IsReversed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public InvestmentAsset Asset { get; set; } = null!;
    public InvestmentPositionSnapshot? Snapshot { get; set; }
}
