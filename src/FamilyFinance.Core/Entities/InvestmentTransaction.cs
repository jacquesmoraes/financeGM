using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class InvestmentTransaction
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AccountId { get; set; }
    public Guid? TransactionId { get; set; }
    public Guid? AssetId { get; set; }
    public DateOnly TransactionDate { get; set; }
    public decimal Amount { get; set; }
    public CashDirection Direction { get; set; }
    public InvestmentMovementKind Kind { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid? ImportedDocumentId { get; set; }
    public Guid? ImportBatchId { get; set; }
    public bool IsReversed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
