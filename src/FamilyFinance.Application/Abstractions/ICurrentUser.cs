using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Abstractions;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    string Email { get; }
    Guid? WorkspaceId { get; }
    WorkspaceRole? Role { get; }
}
