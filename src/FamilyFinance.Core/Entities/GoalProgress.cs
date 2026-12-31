namespace FamilyFinance.Core.Entities;

public class GoalProgress
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid GoalId { get; set; }
    public DateOnly ReferenceDate { get; set; }
    public decimal? Amount { get; set; }
    public bool Completed { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialGoal Goal { get; set; } = null!;
}
