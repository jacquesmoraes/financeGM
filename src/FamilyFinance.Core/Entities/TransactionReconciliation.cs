using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class TransactionReconciliation
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid LeftTransactionId { get; set; }
    public Guid RightTransactionId { get; set; }
    public ReconciliationKind Kind { get; set; }
    public ReconciliationStatus Status { get; set; } = ReconciliationStatus.Suggested;
    public decimal Confidence { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
