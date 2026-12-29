using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class WorkspaceMember
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public WorkspaceRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
}
