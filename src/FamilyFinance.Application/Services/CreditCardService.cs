using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class CreditCardService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly IAuditService _audit;
    private readonly IValidator<UpsertCreditCardRequest> _validator;
    private readonly DocumentCoverageService _coverage;

    public CreditCardService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IUserDirectory users,
        IAuditService audit,
        IValidator<UpsertCreditCardRequest> validator,
        DocumentCoverageService coverage)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
        _audit = audit;
        _validator = validator;
        _coverage = coverage;
    }

    public async Task<IReadOnlyList<CreditCardDto>> ListAsync(CreditCardFilter filter, CancellationToken cancellationToken)
    {
        EnsureWorkspace();

        var query = _db.CreditCards.AsQueryable();
        if (filter.HolderUserId is Guid holderId)
        {
            query = query.Where(x => x.HolderUserId == holderId);
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            query = query.Where(x => x.InstitutionId == institutionId);
        }

        var cards = await query
            .Include(x => x.Institution)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var holders = (await _users.FindByIdsAsync(cards.Select(x => x.HolderUserId), cancellationToken))
            .ToDictionary(x => x.Id);

        return cards.Select(card => new CreditCardDto(
            card.Id,
            card.InstitutionId,
            card.Institution.Name,
            card.HolderUserId,
            holders.TryGetValue(card.HolderUserId, out var holder) ? holder.DisplayName : "Titular",
            card.Name,
            card.LastFourDigits,
            card.CreditLimit,
            card.ClosingDay,
            card.DueDay,
            card.IsActive,
            card.ValidFromMonth,
            card.ValidToMonth)).ToList();
    }

    public async Task<CreditCardDto> CreateAsync(UpsertCreditCardRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        await EnsureInstitutionAsync(request.InstitutionId, cancellationToken);
        await EnsureHolderAsync(request.HolderUserId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var card = new CreditCard
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            InstitutionId = request.InstitutionId,
            HolderUserId = request.HolderUserId,
            Name = request.Name.Trim(),
            LastFourDigits = NormalizeLastFour(request.LastFourDigits),
            CreditLimit = request.CreditLimit,
            ClosingDay = request.ClosingDay,
            DueDay = request.DueDay,
            IsActive = request.IsActive,
            ValidFromMonth = NormalizeMonth(request.ValidFromMonth),
            ValidToMonth = ResolveValidTo(request.ValidToMonth, request.IsActive),
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.CreditCards.Add(card);
        await _db.SaveChangesAsync(cancellationToken);
        await _coverage.EnsureExpectedSourcesAsync(cancellationToken);
        await _audit.WriteAsync("creditcard.created", nameof(CreditCard), card.Id, cancellationToken);
        return (await ListAsync(new CreditCardFilter(null, null), cancellationToken)).First(x => x.Id == card.Id);
    }

    public async Task<CreditCardDto> UpdateAsync(Guid id, UpsertCreditCardRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);
        await EnsureInstitutionAsync(request.InstitutionId, cancellationToken);
        await EnsureHolderAsync(request.HolderUserId, cancellationToken);

        var card = await _db.CreditCards.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Cartão não encontrado.");

        card.InstitutionId = request.InstitutionId;
        card.HolderUserId = request.HolderUserId;
        card.Name = request.Name.Trim();
        card.LastFourDigits = NormalizeLastFour(request.LastFourDigits);
        card.CreditLimit = request.CreditLimit;
        card.ClosingDay = request.ClosingDay;
        card.DueDay = request.DueDay;
        card.IsActive = request.IsActive;
        card.ValidFromMonth = NormalizeMonth(request.ValidFromMonth);
        card.ValidToMonth = ResolveValidTo(request.ValidToMonth, request.IsActive);
        card.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await _coverage.EnsureExpectedSourcesAsync(cancellationToken);
        await _audit.WriteAsync("creditcard.updated", nameof(CreditCard), card.Id, cancellationToken);
        return (await ListAsync(new CreditCardFilter(null, null), cancellationToken)).First(x => x.Id == card.Id);
    }

    private async Task EnsureInstitutionAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var exists = await _db.Institutions.AnyAsync(x => x.Id == institutionId, cancellationToken);
        if (!exists)
        {
            throw new NotFoundException("Instituição não encontrada.");
        }
    }

    private async Task EnsureHolderAsync(Guid holderUserId, CancellationToken cancellationToken)
    {
        var isMember = await _db.WorkspaceMembers.AnyAsync(x => x.UserId == holderUserId, cancellationToken);
        if (!isMember)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["holderUserId"] = ["O titular precisa ser membro do workspace."]
            });
        }
    }

    private static string? NormalizeLastFour(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeMonth(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? ResolveValidTo(string? validToMonth, bool isActive)
    {
        var normalized = NormalizeMonth(validToMonth);
        if (normalized is not null || isActive)
        {
            return normalized;
        }

        var now = DateTime.UtcNow;
        return $"{now.Year:D4}-{now.Month:D2}";
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
