namespace FamilyFinance.Core.Entities;

public class LiabilityValuation
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid LiabilityId { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Liability Liability { get; set; } = null!;
}
