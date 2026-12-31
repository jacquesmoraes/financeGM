namespace FamilyFinance.Core.Entities;

public class BudgetCategoryLimit
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid MonthlyBudgetId { get; set; }
    public Guid CategoryId { get; set; }
    public decimal LimitAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public MonthlyBudget MonthlyBudget { get; set; } = null!;
    public Category Category { get; set; } = null!;
}
