using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class AccountService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly IAuditService _audit;
    private readonly DocumentCoverageService _coverage;
    private readonly IValidator<UpsertAccountRequest> _validator;

    public AccountService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IUserDirectory users,
        IAuditService audit,
        DocumentCoverageService coverage,
        IValidator<UpsertAccountRequest> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
        _audit = audit;
        _coverage = coverage;
        _validator = validator;
    }

    public async Task<IReadOnlyList<AccountDto>> ListAsync(AccountFilter filter, CancellationToken cancellationToken)
    {
        EnsureWorkspace();

        var query = _db.Accounts.AsQueryable();
        if (filter.OwnerUserId is Guid ownerId)
        {
            query = query.Where(x => x.OwnerUserId == ownerId);
        }

        if (filter.Ownership is not null)
        {
            query = query.Where(x => x.Ownership == filter.Ownership);
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            query = query.Where(x => x.InstitutionId == institutionId);
        }

        if (filter.Kind is not null)
        {
            query = query.Where(x => x.Kind == filter.Kind);
        }

        var accounts = await query
            .Include(x => x.Institution)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var ownerIds = accounts.Where(x => x.OwnerUserId.HasValue).Select(x => x.OwnerUserId!.Value);
        var owners = (await _users.FindByIdsAsync(ownerIds, cancellationToken)).ToDictionary(x => x.Id);

        return accounts.Select(account => new AccountDto(
            account.Id,
            account.InstitutionId,
            account.Institution.Name,
            account.Name,
            account.Kind,
            account.Ownership,
            account.OwnerUserId,
            account.OwnerUserId is Guid id && owners.TryGetValue(id, out var owner) ? owner.DisplayName : null,
            account.Currency,
            account.IsActive,
            account.ValidFromMonth,
            account.ValidToMonth)).ToList();
    }

    public async Task<AccountDto> CreateAsync(UpsertAccountRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        await EnsureInstitutionAsync(request.InstitutionId, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);

        try
        {
            var account = FinancialAccount.Create(
                _currentUser.WorkspaceId!.Value,
                request.InstitutionId,
                request.Name,
                request.Kind,
                request.Ownership,
                request.OwnerUserId,
                DateTimeOffset.UtcNow);

            account.IsActive = request.IsActive;
            ApplyValidity(account, request.ValidFromMonth, request.ValidToMonth, request.IsActive);
            _db.Accounts.Add(account);
            await _db.SaveChangesAsync(cancellationToken);
            await _coverage.EnsureExpectedSourcesAsync(cancellationToken);
            await _audit.WriteAsync("account.created", nameof(FinancialAccount), account.Id, cancellationToken);
            return (await ListAsync(new AccountFilter(null, null, null, null), cancellationToken)).First(x => x.Id == account.Id);
        }
        catch (DomainException ex)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["ownership"] = [ex.Message] });
        }
    }

    public async Task<AccountDto> UpdateAsync(Guid id, UpsertAccountRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        await EnsureInstitutionAsync(request.InstitutionId, cancellationToken);
        await EnsureOwnerAsync(request.OwnerUserId, cancellationToken);

        var account = await _db.Accounts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Conta não encontrada.");

        try
        {
            account.InstitutionId = request.InstitutionId;
            account.Update(request.Name, request.Kind, request.Ownership, request.OwnerUserId, request.IsActive, DateTimeOffset.UtcNow);
            ApplyValidity(account, request.ValidFromMonth, request.ValidToMonth, request.IsActive);
            await _db.SaveChangesAsync(cancellationToken);
            await _coverage.EnsureExpectedSourcesAsync(cancellationToken);
            await _audit.WriteAsync("account.updated", nameof(FinancialAccount), account.Id, cancellationToken);
            return (await ListAsync(new AccountFilter(null, null, null, null), cancellationToken)).First(x => x.Id == account.Id);
        }
        catch (DomainException ex)
        {
            throw new ValidationAppException(new Dictionary<string, string[]> { ["ownership"] = [ex.Message] });
        }
    }

    private async Task EnsureInstitutionAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var exists = await _db.Institutions.AnyAsync(x => x.Id == institutionId, cancellationToken);
        if (!exists)
        {
            throw new NotFoundException("Instituição não encontrada.");
        }
    }

    private async Task EnsureOwnerAsync(Guid? ownerUserId, CancellationToken cancellationToken)
    {
        if (ownerUserId is null)
        {
            return;
        }

        var isMember = await _db.WorkspaceMembers.AnyAsync(x => x.UserId == ownerUserId, cancellationToken);
        if (!isMember)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["ownerUserId"] = ["O titular precisa ser membro do workspace."]
            });
        }
    }

    private static void ApplyValidity(FinancialAccount account, string? validFromMonth, string? validToMonth, bool isActive)
    {
        var validTo = validToMonth;
        if (!isActive && string.IsNullOrWhiteSpace(validTo))
        {
            var now = DateTime.UtcNow;
            validTo = $"{now.Year:D4}-{now.Month:D2}";
        }

        account.SetValidity(validFromMonth, validTo);
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
