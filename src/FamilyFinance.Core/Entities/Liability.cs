using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class Liability
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public LiabilityKind Kind { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<LiabilityValuation> Valuations { get; set; } = new List<LiabilityValuation>();
}
