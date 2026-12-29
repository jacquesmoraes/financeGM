namespace FamilyFinance.Core.Entities;

public class FinancialInstitution
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
    public ICollection<FinancialAccount> Accounts { get; set; } = new List<FinancialAccount>();
    public ICollection<CreditCard> CreditCards { get; set; } = new List<CreditCard>();
}
