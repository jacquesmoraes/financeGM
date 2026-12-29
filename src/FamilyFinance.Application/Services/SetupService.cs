using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Seed;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class SetupService
{
    private readonly IAppDbContext _db;
    private readonly IUserDirectory _users;
    private readonly IValidator<BootstrapRequest> _validator;
    private readonly AuthService _authService;

    public SetupService(
        IAppDbContext db,
        IUserDirectory users,
        IValidator<BootstrapRequest> validator,
        AuthService authService)
    {
        _db = db;
        _users = users;
        _validator = validator;
        _authService = authService;
    }

    public async Task<SetupStatusResponse> GetStatusAsync(CancellationToken cancellationToken)
    {
        var anyUsers = await _users.AnyUsersAsync(cancellationToken);
        return new SetupStatusResponse(!anyUsers);
    }

    public async Task<(AuthResponse Auth, string RefreshToken)> BootstrapAsync(
        BootstrapRequest request,
        CancellationToken cancellationToken)
    {
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);

        UserInfo? created = null;
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            if (await _users.AnyUsersAsync(ct))
            {
                throw new ConflictException("O sistema já foi inicializado.");
            }

            var now = DateTimeOffset.UtcNow;
            var user = await _users.CreateAsync(request.Email, request.Password, request.DisplayName, ct);
            created = user;
            var workspace = FinancialWorkspace.CreatePersonal(request.WorkspaceName, now);

            _db.Workspaces.Add(workspace);
            _db.WorkspaceMembers.Add(new WorkspaceMember
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspace.Id,
                UserId = user.Id,
                Role = WorkspaceRole.Owner,
                JoinedAt = now
            });

            foreach (var institution in PersonalInstitutionCatalog.DefaultInstitutions)
            {
                _db.Institutions.Add(new FinancialInstitution
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspace.Id,
                    Name = institution.Name,
                    Code = institution.Code,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspace.Id,
                UserId = user.Id,
                Action = "workspace.bootstrap",
                EntityType = nameof(FinancialWorkspace),
                EntityId = workspace.Id,
                OccurredAt = now
            });

            await _db.SaveChangesAsync(ct);
            await CategoryCatalogSeeder.EnsureAsync(_db, workspace.Id, ct);
        }, cancellationToken);

        return await _authService.IssueSessionAsync(created!, cancellationToken);
    }
}
