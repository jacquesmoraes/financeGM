namespace FamilyFinance.Core.Entities;

public class AssetValuation
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AssetId { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public PatrimonialAsset Asset { get; set; } = null!;
}
