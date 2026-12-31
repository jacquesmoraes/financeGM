namespace FamilyFinance.Core.Entities;

public class AnnualBudget
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public int Year { get; set; }
    public decimal? AnnualContributionTarget { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
