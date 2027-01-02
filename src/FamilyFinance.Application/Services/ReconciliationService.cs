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
    private readonly InvoiceService _invoices;
    private readonly ContributionReviewService _contributions;
    private readonly ExpenseLabelService _labels;

    public ReconciliationService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        InvoiceService invoices,
        ContributionReviewService contributions,
        ExpenseLabelService labels)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _invoices = invoices;
        _contributions = contributions;
        _labels = labels;
    }

    public async Task<IReadOnlyList<ReconciliationDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var items = await _db.TransactionReconciliations
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return await ToDtosAsync(items, cancellationToken);
    }

    public async Task<IReadOnlyList<ReconciliationDto>> SuggestAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var transactions = await _db.Transactions.Where(x => !x.IsReversed).ToListAsync(cancellationToken);
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var existing = await _db.TransactionReconciliations.ToListAsync(cancellationToken);
        var blocked = existing
            .Where(x => x.Status is ReconciliationStatus.Suggested or ReconciliationStatus.Confirmed)
            .SelectMany(x => RemainingCapacity(x, transactions) <= 0
                ? new[] { x.LeftTransactionId, x.RightTransactionId }
                : Array.Empty<Guid>())
            .ToHashSet();
        var candidates = transactions
            .Where(x => !blocked.Contains(x.Id))
            .Select(x => new ReconciliationCandidate(
                x.Id,
                x.AccountId,
                x.CreditCardId,
                x.TransactionDate,
                x.Amount,
                x.Kind,
                x.Direction,
                x.NormalizedDescription,
                x.AccountId is Guid accountId && accounts.TryGetValue(accountId, out var account) ? account.Kind : null))
            .ToList();

        var now = DateTimeOffset.UtcNow;
        foreach (var suggestion in ReconciliationMatcher.Suggest(candidates))
        {
            var pair = existing.FirstOrDefault(x =>
                (x.LeftTransactionId == suggestion.LeftTransactionId && x.RightTransactionId == suggestion.RightTransactionId)
                || (x.LeftTransactionId == suggestion.RightTransactionId && x.RightTransactionId == suggestion.LeftTransactionId));
            if (pair is not null)
            {
                if (pair.Status is ReconciliationStatus.Suggested or ReconciliationStatus.Confirmed or ReconciliationStatus.Rejected)
                {
                    continue;
                }

                pair.LeftTransactionId = suggestion.LeftTransactionId;
                pair.RightTransactionId = suggestion.RightTransactionId;
                pair.Kind = suggestion.Kind;
                pair.Status = ReconciliationStatus.Suggested;
                pair.Confidence = suggestion.Confidence;
                pair.Amount = suggestion.Amount;
                pair.LeftPreviousKind = null;
                pair.RightPreviousKind = null;
                pair.LeftPreviousReviewStatus = null;
                pair.RightPreviousReviewStatus = null;
                pair.UpdatedAt = now;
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
                Amount = suggestion.Amount,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await ListAsync(cancellationToken);
    }

    public async Task<ReconciliationDto> ConfirmAsync(Guid id, CancellationToken cancellationToken)
        => await MutateAsync(() => SetStatusAsync(id, ReconciliationStatus.Confirmed, cancellationToken), cancellationToken);

    public async Task<ReconciliationDto> RejectAsync(Guid id, CancellationToken cancellationToken)
        => await SetStatusAsync(id, ReconciliationStatus.Rejected, cancellationToken);

    public async Task<ReconciliationDto> UndoAsync(Guid id, CancellationToken cancellationToken)
        => await MutateAsync(() => SetStatusAsync(id, ReconciliationStatus.Undone, cancellationToken), cancellationToken);

    public async Task LinkManualAsync(Guid leftId, Guid rightId, ReconciliationKind kind, decimal? amount, CancellationToken cancellationToken)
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
        await EnsureMonthsOpenAsync(left, right, cancellationToken);
        var linkedAmount = amount ?? Math.Min(left.Amount, right.Amount);
        var entity = await _db.TransactionReconciliations.FirstOrDefaultAsync(
            x => (x.LeftTransactionId == left.Id && x.RightTransactionId == right.Id)
                || (x.LeftTransactionId == right.Id && x.RightTransactionId == left.Id),
            cancellationToken);
        await EnsureCompatibleAsync(left, right, kind, linkedAmount, entity?.Id, cancellationToken);

        if (entity is null)
        {
            entity = new TransactionReconciliation
            {
                Id = Guid.NewGuid(),
                WorkspaceId = _currentUser.WorkspaceId!.Value,
                LeftTransactionId = left.Id,
                RightTransactionId = right.Id,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _db.TransactionReconciliations.Add(entity);
        }

        entity.Kind = kind;
        entity.Status = ReconciliationStatus.Confirmed;
        entity.Confidence = 1m;
        entity.Amount = linkedAmount;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await ApplyConfirmedKindsAsync(entity, left, right, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("reconciliation.manual", nameof(TransactionReconciliation), entity.Id, cancellationToken);
        await RebuildAsync(cancellationToken);
    }

    public Task LinkManualAndRebuildAsync(Guid leftId, Guid rightId, ReconciliationKind kind, decimal? amount, CancellationToken cancellationToken)
        => MutateAsync(async () =>
        {
            await LinkManualAsync(leftId, rightId, kind, amount, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task InvalidateForTransactionsAsync(IReadOnlyCollection<Guid> transactionIds, CancellationToken cancellationToken)
    {
        if (transactionIds.Count == 0)
        {
            return;
        }

        var items = await _db.TransactionReconciliations
            .Where(x => transactionIds.Contains(x.LeftTransactionId) || transactionIds.Contains(x.RightTransactionId))
            .Where(x => x.Status == ReconciliationStatus.Suggested || x.Status == ReconciliationStatus.Confirmed)
            .ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            if (item.Status == ReconciliationStatus.Confirmed)
            {
                await RestoreKindsAsync(item, cancellationToken);
            }

            item.Status = ReconciliationStatus.Invalidated;
            item.UpdatedAt = DateTimeOffset.UtcNow;
        }

        if (items.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<ReconciliationDto> SetStatusAsync(Guid id, ReconciliationStatus status, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var entity = await _db.TransactionReconciliations.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Conciliação não encontrada.");
        var left = await _db.Transactions.FirstAsync(x => x.Id == entity.LeftTransactionId, cancellationToken);
        var right = await _db.Transactions.FirstAsync(x => x.Id == entity.RightTransactionId, cancellationToken);
        if (status is ReconciliationStatus.Confirmed or ReconciliationStatus.Undone)
        {
            await EnsureMonthsOpenAsync(left, right, cancellationToken);
        }

        if (status == ReconciliationStatus.Confirmed)
        {
            if (entity.Status is not ReconciliationStatus.Suggested and not ReconciliationStatus.Undone)
            {
                throw new ConflictException("Somente sugestões ou conciliações desfeitas podem ser confirmadas.");
            }

            var amount = entity.Amount > 0 ? entity.Amount : Math.Min(left.Amount, right.Amount);
            await EnsureCompatibleAsync(left, right, entity.Kind, amount, entity.Id, cancellationToken);
            entity.Amount = amount;
            await ApplyConfirmedKindsAsync(entity, left, right, cancellationToken);
        }
        else if (status == ReconciliationStatus.Undone)
        {
            if (entity.Status != ReconciliationStatus.Confirmed)
            {
                throw new ConflictException("Somente conciliações confirmadas podem ser desfeitas.");
            }

            await RestoreKindsAsync(entity, cancellationToken);
        }
        else if (status == ReconciliationStatus.Rejected && entity.Status != ReconciliationStatus.Suggested)
        {
            throw new ConflictException("Somente sugestões podem ser rejeitadas.");
        }

        entity.Status = status;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync($"reconciliation.{status.ToString().ToLowerInvariant()}", nameof(TransactionReconciliation), entity.Id, cancellationToken);
        return (await ToDtosAsync([entity], cancellationToken)).Single();
    }

    private async Task EnsureCompatibleAsync(
        Transaction left,
        Transaction right,
        ReconciliationKind kind,
        decimal amount,
        Guid? currentId,
        CancellationToken cancellationToken)
    {
        if (amount <= 0 || amount > left.Amount || amount > right.Amount)
        {
            throw new ConflictException("O valor conciliado precisa caber nos dois lançamentos.");
        }

        if (left.Direction == right.Direction)
        {
            throw new ConflictException("A conciliação exige uma saída e uma entrada.");
        }

        if (kind == ReconciliationKind.InvoicePayment)
        {
            var cardSide = left.CreditCardId is not null ? left : right.CreditCardId is not null ? right : null;
            var accountSide = left.AccountId is not null ? left : right.AccountId is not null ? right : null;
            if (cardSide is null || accountSide is null)
            {
                throw new ConflictException("Pagamento de fatura exige um lançamento da conta e outro do cartão.");
            }
        }
        else if (left.AccountId is null || right.AccountId is null || left.AccountId == right.AccountId)
        {
            throw new ConflictException("Transferência interna exige duas contas diferentes.");
        }

        var confirmed = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Id != currentId)
            .Where(x => x.LeftTransactionId == left.Id || x.RightTransactionId == left.Id
                || x.LeftTransactionId == right.Id || x.RightTransactionId == right.Id)
            .ToListAsync(cancellationToken);

        if (UsedAmount(left, confirmed) + amount > left.Amount || UsedAmount(right, confirmed) + amount > right.Amount)
        {
            throw new ConflictException("Os lançamentos já estão conciliados além do valor disponível.");
        }
    }

    private async Task ApplyConfirmedKindsAsync(
        TransactionReconciliation entity,
        Transaction left,
        Transaction right,
        CancellationToken cancellationToken)
    {
        entity.LeftPreviousKind ??= left.Kind;
        entity.RightPreviousKind ??= right.Kind;
        entity.LeftPreviousReviewStatus ??= left.ReviewStatus;
        entity.RightPreviousReviewStatus ??= right.ReviewStatus;
        var confirmed = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Id != entity.Id)
            .Where(x => x.LeftTransactionId == left.Id || x.RightTransactionId == left.Id
                || x.LeftTransactionId == right.Id || x.RightTransactionId == right.Id)
            .ToListAsync(cancellationToken);
        var amount = entity.Amount > 0 ? entity.Amount : Math.Min(left.Amount, right.Amount);
        var confirmedKind = entity.Kind == ReconciliationKind.InternalTransfer
            ? TransactionKind.Transfer
            : TransactionKind.InvoicePayment;
        ApplySide(left, confirmedKind, UsedAmount(left, confirmed) + amount);
        ApplySide(right, confirmedKind, UsedAmount(right, confirmed) + amount);
    }

    private static void ApplySide(Transaction transaction, TransactionKind confirmedKind, decimal covered)
    {
        var now = DateTimeOffset.UtcNow;
        if (covered < transaction.Amount)
        {
            if (!transaction.ManualKind)
            {
                transaction.Kind = TransactionKind.Other;
            }

            transaction.ReviewStatus = ReviewStatus.Pending;
        }
        else
        {
            transaction.Kind = confirmedKind;
            transaction.ReviewStatus = ReviewStatus.Confirmed;
        }

        transaction.UpdatedAt = now;
    }

    private async Task RestoreKindsAsync(TransactionReconciliation entity, CancellationToken cancellationToken)
    {
        var others = await _db.TransactionReconciliations
            .Where(x => x.Id != entity.Id && x.Status == ReconciliationStatus.Confirmed)
            .Where(x => x.LeftTransactionId == entity.LeftTransactionId || x.RightTransactionId == entity.LeftTransactionId
                || x.LeftTransactionId == entity.RightTransactionId || x.RightTransactionId == entity.RightTransactionId)
            .ToListAsync(cancellationToken);

        var left = await _db.Transactions.FirstAsync(x => x.Id == entity.LeftTransactionId, cancellationToken);
        var right = await _db.Transactions.FirstAsync(x => x.Id == entity.RightTransactionId, cancellationToken);
        var confirmedKind = entity.Kind == ReconciliationKind.InternalTransfer
            ? TransactionKind.Transfer
            : TransactionKind.InvoicePayment;
        RestoreSide(left, others, confirmedKind, entity.LeftPreviousKind, entity.LeftPreviousReviewStatus);
        RestoreSide(right, others, confirmedKind, entity.RightPreviousKind, entity.RightPreviousReviewStatus);
    }

    private static void RestoreSide(
        Transaction transaction,
        IReadOnlyList<TransactionReconciliation> others,
        TransactionKind confirmedKind,
        TransactionKind? previousKind,
        ReviewStatus? previousReview)
    {
        if (transaction.IsReversed)
        {
            return;
        }

        var remaining = UsedAmount(transaction, others);
        var now = DateTimeOffset.UtcNow;
        if (remaining <= 0)
        {
            if (!transaction.ManualKind || transaction.Kind == confirmedKind || transaction.Kind == TransactionKind.Other)
            {
                transaction.Kind = previousKind ?? transaction.OriginalKind;
            }

            transaction.ReviewStatus = previousReview
                ?? (transaction.Kind == TransactionKind.Other ? ReviewStatus.Pending : transaction.ReviewStatus);
            transaction.UpdatedAt = now;
            return;
        }

        if (remaining < transaction.Amount)
        {
            if (!transaction.ManualKind)
            {
                transaction.Kind = TransactionKind.Other;
            }

            transaction.ReviewStatus = ReviewStatus.Pending;
            transaction.UpdatedAt = now;
        }
    }

    private async Task EnsureMonthsOpenAsync(Transaction left, Transaction right, CancellationToken cancellationToken)
    {
        var months = new[] { left.CompetenceMonth, right.CompetenceMonth }
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct()
            .ToList();
        if (await _db.MonthlyCloses.AnyAsync(x => months.Contains(x.CompetenceMonth) && x.Status == MonthlyCloseStatus.Closed, cancellationToken))
        {
            throw new ConflictException("Não é possível alterar a conciliação de um mês fechado. Reabra o mês antes.");
        }
    }

    private async Task<T> MutateAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        T? result = default;
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            result = await action();
            await RebuildAsync(ct);
        }, cancellationToken);
        return result!;
    }

    private async Task RebuildAsync(CancellationToken cancellationToken)
    {
        await _invoices.RebuildAsync(cancellationToken);
        await _contributions.RefreshAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ReconciliationDto>> ToDtosAsync(
        IReadOnlyList<TransactionReconciliation> items,
        CancellationToken cancellationToken)
    {
        var ids = items.SelectMany(x => new[] { x.LeftTransactionId, x.RightTransactionId }).Distinct().ToList();
        var transactions = await _db.Transactions.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        var accountIds = transactions.Values.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cardIds = transactions.Values.Where(x => x.CreditCardId.HasValue).Select(x => x.CreditCardId!.Value).Distinct().ToList();
        var accountEntities = await _db.Accounts.Where(x => accountIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var cardEntities = await _db.CreditCards.Where(x => cardIds.Contains(x.Id)).ToListAsync(cancellationToken);
        var institutionIds = accountEntities.Select(x => x.InstitutionId).Concat(cardEntities.Select(x => x.InstitutionId)).Distinct().ToList();
        var institutions = await _db.Institutions.Where(x => institutionIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var accounts = accountEntities.ToDictionary(x => x.Id);
        var cards = cardEntities.ToDictionary(x => x.Id);
        var labelsByTransaction = await _labels.MapByTransactionIdsAsync(ids, cancellationToken);
        return items.Select(item => ToDto(item, transactions, accounts, cards, institutions, labelsByTransaction)).Where(x => x is not null).Cast<ReconciliationDto>().ToList();
    }

    private static ReconciliationDto? ToDto(
        TransactionReconciliation item,
        IReadOnlyDictionary<Guid, Transaction> transactions,
        IReadOnlyDictionary<Guid, FinancialAccount> accounts,
        IReadOnlyDictionary<Guid, CreditCard> cards,
        IReadOnlyDictionary<Guid, string> institutions,
        IReadOnlyDictionary<Guid, IReadOnlyList<ExpenseLabelDto>> labelsByTransaction)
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
            right.Amount,
            item.Amount > 0 ? item.Amount : Math.Min(left.Amount, right.Amount),
            left.AccountId is Guid leftAccount && accounts.TryGetValue(leftAccount, out var leftAccountEntity) ? leftAccountEntity.Name : null,
            left.CreditCardId is Guid leftCard && cards.TryGetValue(leftCard, out var leftCardEntity) ? leftCardEntity.Name : null,
            InstitutionName(left, accounts, cards, institutions),
            right.AccountId is Guid rightAccount && accounts.TryGetValue(rightAccount, out var rightAccountEntity) ? rightAccountEntity.Name : null,
            right.CreditCardId is Guid rightCard && cards.TryGetValue(rightCard, out var rightCardEntity) ? rightCardEntity.Name : null,
            InstitutionName(right, accounts, cards, institutions),
            ExpenseLabelService.LabelsFor(labelsByTransaction, left.Id),
            ExpenseLabelService.LabelsFor(labelsByTransaction, right.Id));
    }

    private static string? InstitutionName(
        Transaction transaction,
        IReadOnlyDictionary<Guid, FinancialAccount> accounts,
        IReadOnlyDictionary<Guid, CreditCard> cards,
        IReadOnlyDictionary<Guid, string> institutions)
    {
        Guid? institutionId = null;
        if (transaction.AccountId is Guid accountId && accounts.TryGetValue(accountId, out var account))
        {
            institutionId = account.InstitutionId;
        }
        else if (transaction.CreditCardId is Guid cardId && cards.TryGetValue(cardId, out var card))
        {
            institutionId = card.InstitutionId;
        }

        return institutionId is Guid id && institutions.TryGetValue(id, out var name) ? name : null;
    }

    private static decimal RemainingCapacity(TransactionReconciliation item, IReadOnlyList<Transaction> transactions)
    {
        if (item.Status != ReconciliationStatus.Confirmed)
        {
            return 0;
        }

        var left = transactions.FirstOrDefault(x => x.Id == item.LeftTransactionId);
        var right = transactions.FirstOrDefault(x => x.Id == item.RightTransactionId);
        if (left is null || right is null)
        {
            return 0;
        }

        return Math.Min(left.Amount, right.Amount) - (item.Amount > 0 ? item.Amount : Math.Min(left.Amount, right.Amount));
    }

    private static decimal UsedAmount(Transaction transaction, IEnumerable<TransactionReconciliation> items)
        => items.Where(x => x.LeftTransactionId == transaction.Id || x.RightTransactionId == transaction.Id)
            .Sum(x => x.Amount > 0 ? x.Amount : transaction.Amount);

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
