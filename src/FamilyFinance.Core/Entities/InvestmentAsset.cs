namespace FamilyFinance.Core.Entities;

public class InvestmentAsset
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AccountId { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid? HolderUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AssetClass { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialAccount Account { get; set; } = null!;
    public ICollection<InvestmentPosition> Positions { get; set; } = new List<InvestmentPosition>();
}
