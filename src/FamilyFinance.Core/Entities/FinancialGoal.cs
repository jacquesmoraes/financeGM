using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class FinancialGoal
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public GoalKind Kind { get; set; }
    public GoalMetric Metric { get; set; } = GoalMetric.Manual;
    public GoalStatus Status { get; set; } = GoalStatus.Open;
    public GoalRecurrence Recurrence { get; set; } = GoalRecurrence.None;
    public int Year { get; set; }
    public decimal? TargetAmount { get; set; }
    public DateOnly? TargetDate { get; set; }
    public Guid? LinkedAssetId { get; set; }
    public Guid? LinkedLiabilityId { get; set; }
    public bool TargetConfirmed { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<GoalProgress> ProgressEntries { get; set; } = new List<GoalProgress>();
}
