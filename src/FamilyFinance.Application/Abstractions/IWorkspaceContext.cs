using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Abstractions;

public interface IWorkspaceContext
{
    Guid? WorkspaceId { get; }
    Guid? UserId { get; }
    WorkspaceRole? Role { get; }
    void Set(Guid workspaceId, Guid userId, WorkspaceRole role);
}
