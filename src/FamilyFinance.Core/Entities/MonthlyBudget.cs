namespace FamilyFinance.Core.Entities;

public class MonthlyBudget
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public decimal? FamilyExpenseLimit { get; set; }
    public decimal? MonthlyContributionTarget { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<BudgetCategoryLimit> CategoryLimits { get; set; } = new List<BudgetCategoryLimit>();
}
