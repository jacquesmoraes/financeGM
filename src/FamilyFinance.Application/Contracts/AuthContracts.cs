using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record BootstrapRequest(string DisplayName, string Email, string Password, string WorkspaceName);

public sealed record LoginRequest(string Email, string Password);

public sealed record AcceptInvitationRequest(string Token, string DisplayName, string Password);

public sealed record CreateInvitationRequest(string Email);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    UserDto User,
    IReadOnlyList<WorkspaceDto> Workspaces);

public sealed record UserDto(Guid Id, string Email, string DisplayName);

public sealed record WorkspaceDto(Guid Id, string Name, WorkspaceType Type, WorkspaceRole Role);

public sealed record SetupStatusResponse(bool RequiresBootstrap);

public sealed record InvitationDto(
    Guid Id,
    string Email,
    InvitationStatus Status,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt,
    string? InviteToken);

public sealed record MemberDto(Guid UserId, string Email, string DisplayName, WorkspaceRole Role, DateTimeOffset JoinedAt);
