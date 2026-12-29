using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Persistence;

public sealed class WorkspaceContext : IWorkspaceContext
{
    public Guid? WorkspaceId { get; private set; }
    public Guid? UserId { get; private set; }
    public WorkspaceRole? Role { get; private set; }

    public void Set(Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        WorkspaceId = workspaceId;
        UserId = userId;
        Role = role;
    }
}
