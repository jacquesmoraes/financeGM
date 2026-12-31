namespace FamilyFinance.Core.Entities;

public class CreditCard
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid HolderUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? LastFourDigits { get; set; }
    public decimal? CreditLimit { get; set; }
    public int? ClosingDay { get; set; }
    public int? DueDay { get; set; }
    public bool IsActive { get; set; } = true;
    public string? ValidFromMonth { get; set; }
    public string? ValidToMonth { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
    public FinancialInstitution Institution { get; set; } = null!;
}
