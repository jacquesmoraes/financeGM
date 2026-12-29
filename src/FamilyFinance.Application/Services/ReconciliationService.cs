using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class ReconciliationService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;

    public ReconciliationService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
    }

    public async Task<IReadOnlyList<ReconciliationDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var items = await _db.TransactionReconciliations
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var ids = items.SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId }).Distinct().ToList();
        var transactions = await _db.Transactions.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        return items.Select(item => ToDto(item, transactions)).Where(x => x is not null).Cast<ReconciliationDto>().ToList();
    }

    public async Task<IReadOnlyList<ReconciliationDto>> SuggestAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var transactions = await _db.Transactions.Where(x => !x.IsReversed).ToListAsync(cancellationToken);
        var existing = await _db.TransactionReconciliations.ToListAsync(cancellationToken);
        var blocked = existing
            .Where(x => x.Status != ReconciliationStatus.Rejected)
            .SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId })
            .ToHashSet();
        var candidates = transactions
            .Where(x => !blocked.Contains(x.Id))
            .Select(x => new ReconciliationCandidate(x.Id, x.AccountId, x.CreditCardId, x.TransactionDate, x.Amount, x.Kind, x.Direction))
            .ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var suggestion in ReconciliationMatcher.Suggest(candidates))
        {
            if (existing.Any(x =>
                    x.LeftTransactionId == suggestion.LeftTransactionId && x.RightTransactionId == suggestion.RightTransactionId
                    || x.LeftTransactionId == suggestion.RightTransactionId && x.RightTransactionId == suggestion.LeftTransactionId))
            {
                continue;
            }

            _db.TransactionReconciliations.Add(new TransactionReconciliation
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                LeftTransactionId = suggestion.LeftTransactionId,
                RightTransactionId = suggestion.RightTransactionId,
                Kind = suggestion.Kind,
                Status = ReconciliationStatus.Suggested,
                Confidence = suggestion.Confidence,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<ReconciliationDto> ConfirmAsync(Guid id, CancellationToken cancellationToken)
        => await SetStatusAsync(id, ReconciliationStatus.Confirmed, cancellationToken);

    public async Task<ReconciliationDto> RejectAsync(Guid id, CancellationToken cancellationToken)
        => await SetStatusAsync(id, ReconciliationStatus.Rejected, cancellationToken);

    public async Task LinkManualAsync(Guid leftId, Guid rightId, ReconciliationKind kind, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        if (leftId == rightId)
        {
            throw new ConflictException("Escolha dois lançamentos diferentes.");
        }

        var left = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == leftId && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        var right = await _db.Transactions.FirstOrDefaultAsync(x => x.Id == rightId && !x.IsReversed, cancellationToken)
            ?? throw new NotFoundException("Lançamento não encontrado.");

        _db.TransactionReconciliations.Add(new TransactionReconciliation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            LeftTransactionId = left.Id,
            RightTransactionId = right.Id,
            Kind = kind,
            Status = ReconciliationStatus.Confirmed,
            Confidence = 1m,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("reconciliation.manual", nameof(TransactionReconciliation), left.Id, cancellationToken);
    }

    private async Task<ReconciliationDto> SetStatusAsync(Guid id, ReconciliationStatus status, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var entity = await _db.TransactionReconciliations.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Conciliação não encontrada.");
        entity.Status = status;
        entity.UpdatedAt = DateTimeOffset.UtcNow;

        if (status == ReconciliationStatus.Confirmed && entity.Kind == ReconciliationKind.InternalTransfer)
        {
            var left = await _db.Transactions.FirstAsync(x => x.Id == entity.LeftTransactionId, cancellationToken);
            var right = await _db.Transactions.FirstAsync(x => x.Id == entity.RightTransactionId, cancellationToken);
            left.Kind = TransactionKind.Transfer;
            right.Kind = TransactionKind.Transfer;
            left.UpdatedAt = entity.UpdatedAt;
            right.UpdatedAt = entity.UpdatedAt;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync($"reconciliation.{status.ToString().ToLowerInvariant()}", nameof(TransactionReconciliation), entity.Id, cancellationToken);
        var map = await _db.Transactions
            .Where(x => x.Id == entity.LeftTransactionId || x.Id == entity.RightTransactionId)
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return ToDto(entity, map)!;
    }

    private static ReconciliationDto? ToDto(TransactionReconciliation item, IReadOnlyDictionary<Guid, Transaction> transactions)
    {
        if (!transactions.TryGetValue(item.LeftTransactionId, out var left) || !transactions.TryGetValue(item.RightTransactionId, out var right))
        {
            return null;
        }

        return new ReconciliationDto(
            item.Id,
            item.Kind,
            item.Status,
            item.Confidence,
            left.Id,
            left.OriginalDescription,
            left.TransactionDate,
            left.Amount,
            right.Id,
            right.OriginalDescription,
            right.TransactionDate,
            right.Amount);
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
