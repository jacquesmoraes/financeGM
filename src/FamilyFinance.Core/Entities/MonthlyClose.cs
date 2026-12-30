using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class MonthlyClose
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public MonthlyCloseStatus Status { get; set; } = MonthlyCloseStatus.Open;
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
