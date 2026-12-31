using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class PatrimonialAsset
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public PatrimonialAssetKind Kind { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<AssetValuation> Valuations { get; set; } = new List<AssetValuation>();
}
