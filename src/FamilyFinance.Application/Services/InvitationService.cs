using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Rules;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class InvitationService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly ITokenService _tokens;
    private readonly IAuditService _audit;
    private readonly AuthService _authService;
    private readonly IValidator<CreateInvitationRequest> _createValidator;
    private readonly IValidator<AcceptInvitationRequest> _acceptValidator;

    public InvitationService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IUserDirectory users,
        ITokenService tokens,
        IAuditService audit,
        AuthService authService,
        IValidator<CreateInvitationRequest> createValidator,
        IValidator<AcceptInvitationRequest> acceptValidator)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
        _tokens = tokens;
        _audit = audit;
        _authService = authService;
        _createValidator = createValidator;
        _acceptValidator = acceptValidator;
    }

    public async Task<IReadOnlyList<InvitationDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var items = await _db.WorkspaceInvitations
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return items.Select(x => ToDto(x, inviteToken: null)).ToList();
    }

    public async Task<InvitationDto> CreateAsync(CreateInvitationRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        WorkspaceRules.EnsureOwnerCanInvite(_currentUser.Role ?? WorkspaceRole.Member);
        await ValidationHelper.ValidateAsync(_createValidator, request, cancellationToken);

        var email = request.Email.Trim().ToLowerInvariant();
        var existingUser = await _users.FindByEmailAsync(email, cancellationToken);
        if (existingUser is not null)
        {
            var alreadyMember = await _db.WorkspaceMembers.AnyAsync(x => x.UserId == existingUser.Id, cancellationToken);
            if (alreadyMember)
            {
                throw new ConflictException("Este e-mail já pertence ao workspace.");
            }
        }

        var pending = await _db.WorkspaceInvitations.AnyAsync(
            x => x.Email == email && x.Status == InvitationStatus.Pending && x.ExpiresAt > DateTimeOffset.UtcNow,
            cancellationToken);
        if (pending)
        {
            throw new ConflictException("Já existe um convite pendente para este e-mail.");
        }

        var rawToken = _tokens.CreateRefreshToken();
        var now = DateTimeOffset.UtcNow;
        var invitation = new WorkspaceInvitation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            Email = email,
            TokenHash = _tokens.HashToken(rawToken),
            Role = WorkspaceRole.Member,
            Status = InvitationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now.AddDays(7),
            CreatedByUserId = _currentUser.UserId
        };

        _db.WorkspaceInvitations.Add(invitation);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("invitation.created", nameof(WorkspaceInvitation), invitation.Id, cancellationToken);

        return ToDto(invitation, rawToken);
    }

    public async Task<(AuthResponse Auth, string RefreshToken)> AcceptAsync(
        AcceptInvitationRequest request,
        CancellationToken cancellationToken)
    {
        await ValidationHelper.ValidateAsync(_acceptValidator, request, cancellationToken);

        var hash = _tokens.HashToken(request.Token);
        var invitation = await _db.WorkspaceInvitations
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken)
            ?? throw new NotFoundException("Convite não encontrado.");

        var now = DateTimeOffset.UtcNow;
        if (invitation.Status != InvitationStatus.Pending || invitation.ExpiresAt <= now)
        {
            invitation.Status = invitation.ExpiresAt <= now ? InvitationStatus.Expired : invitation.Status;
            await _db.SaveChangesAsync(cancellationToken);
            throw new ConflictException("Este convite não está mais disponível.");
        }

        var existing = await _users.FindByEmailAsync(invitation.Email, cancellationToken);
        UserInfo user;
        if (existing is null)
        {
            user = await _users.CreateAsync(invitation.Email, request.Password, request.DisplayName, cancellationToken);
        }
        else
        {
            user = await _users.ValidateCredentialsAsync(invitation.Email, request.Password, cancellationToken)
                ?? throw new UnauthorizedAppException("Este e-mail já possui cadastro. Informe a senha atual para aceitar o convite.");
        }

        var alreadyMember = await _db.WorkspaceMembers
            .IgnoreQueryFilters()
            .AnyAsync(x => x.WorkspaceId == invitation.WorkspaceId && x.UserId == user.Id, cancellationToken);

        if (!alreadyMember)
        {
            _db.WorkspaceMembers.Add(new WorkspaceMember
            {
                Id = Guid.NewGuid(),
                WorkspaceId = invitation.WorkspaceId,
                UserId = user.Id,
                Role = invitation.Role,
                JoinedAt = now
            });
        }

        invitation.Status = InvitationStatus.Accepted;
        invitation.AcceptedAt = now;

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            WorkspaceId = invitation.WorkspaceId,
            UserId = user.Id,
            Action = "invitation.accepted",
            EntityType = nameof(WorkspaceInvitation),
            EntityId = invitation.Id,
            OccurredAt = now
        });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Este convite já foi aceito.");
        }

        return await _authService.IssueSessionAsync(user, cancellationToken);
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }

    private static InvitationDto ToDto(WorkspaceInvitation invitation, string? inviteToken) =>
        new(invitation.Id, invitation.Email, invitation.Status, invitation.ExpiresAt, invitation.CreatedAt, inviteToken);
}
