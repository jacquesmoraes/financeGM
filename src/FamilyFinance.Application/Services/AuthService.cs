using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class AuthService
{
    private readonly IAppDbContext _db;
    private readonly IUserDirectory _users;
    private readonly ITokenService _tokens;
    private readonly IValidator<LoginRequest> _loginValidator;

    public AuthService(
        IAppDbContext db,
        IUserDirectory users,
        ITokenService tokens,
        IValidator<LoginRequest> loginValidator)
    {
        _db = db;
        _users = users;
        _tokens = tokens;
        _loginValidator = loginValidator;
    }

    public async Task<(AuthResponse Auth, string RefreshToken)> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        await ValidationHelper.ValidateAsync(_loginValidator, request, cancellationToken);

        var user = await _users.ValidateCredentialsAsync(request.Email, request.Password, cancellationToken)
            ?? throw new UnauthorizedAppException("E-mail ou senha inválidos.");

        return await IssueSessionAsync(user, cancellationToken);
    }

    public async Task<(AuthResponse Auth, string RefreshToken)> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var hash = _tokens.HashToken(refreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (stored is null || !stored.IsActive(now))
        {
            throw new UnauthorizedAppException("Sessão expirada. Faça login novamente.");
        }

        stored.RevokedAt = now;
        var user = await _users.FindByIdAsync(stored.UserId, cancellationToken)
            ?? throw new UnauthorizedAppException("Sessão inválida.");

        await _db.SaveChangesAsync(cancellationToken);
        return await IssueSessionAsync(user, cancellationToken);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = _tokens.HashToken(refreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return;
        }

        stored.RevokedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuthResponse> GetCurrentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId, cancellationToken)
            ?? throw new UnauthorizedAppException("Usuário não encontrado.");

        var workspaces = await LoadWorkspacesAsync(user.Id, cancellationToken);
        var access = _tokens.CreateAccessToken(user.Id, user.Email, user.DisplayName);
        return new AuthResponse(access.AccessToken, access.ExpiresAt, new UserDto(user.Id, user.Email, user.DisplayName), workspaces);
    }

    public async Task<(AuthResponse Auth, string RefreshToken)> IssueSessionAsync(
        UserInfo user,
        CancellationToken cancellationToken)
    {
        var access = _tokens.CreateAccessToken(user.Id, user.Email, user.DisplayName);
        var refresh = _tokens.CreateRefreshToken();
        var now = DateTimeOffset.UtcNow;

        _db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = _tokens.HashToken(refresh),
            CreatedAt = now,
            ExpiresAt = now.AddDays(14)
        });

        await _db.SaveChangesAsync(cancellationToken);

        var workspaces = await LoadWorkspacesAsync(user.Id, cancellationToken);
        var auth = new AuthResponse(
            access.AccessToken,
            access.ExpiresAt,
            new UserDto(user.Id, user.Email, user.DisplayName),
            workspaces);

        return (auth, refresh);
    }

    private async Task<IReadOnlyList<WorkspaceDto>> LoadWorkspacesAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await _db.WorkspaceMembers
            .IgnoreQueryFilters()
            .Where(x => x.UserId == userId)
            .Join(
                _db.Workspaces.IgnoreQueryFilters(),
                member => member.WorkspaceId,
                workspace => workspace.Id,
                (member, workspace) => new WorkspaceDto(workspace.Id, workspace.Name, workspace.Type, member.Role))
            .ToListAsync(cancellationToken);
    }
}
