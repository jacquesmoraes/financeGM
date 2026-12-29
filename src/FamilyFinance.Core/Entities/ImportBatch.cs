using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class ImportBatch
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public ImportBatchStatus Status { get; set; } = ImportBatchStatus.Preview;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
    public ICollection<ImportedDocument> Documents { get; set; } = new List<ImportedDocument>();
}
