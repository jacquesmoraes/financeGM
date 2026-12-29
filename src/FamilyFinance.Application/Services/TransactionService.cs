using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class TransactionService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public TransactionService(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<TransactionDto>> ListAsync(TransactionFilter filter, CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var query = _db.Transactions.Where(x => !x.IsReversed);
        if (filter.From is DateOnly from)
        {
            query = query.Where(x => x.TransactionDate >= from);
        }

        if (filter.To is DateOnly to)
        {
            query = query.Where(x => x.TransactionDate <= to);
        }

        if (filter.AccountId is Guid accountId)
        {
            query = query.Where(x => x.AccountId == accountId);
        }

        if (filter.CreditCardId is Guid cardId)
        {
            query = query.Where(x => x.CreditCardId == cardId);
        }

        if (filter.Kind is not null)
        {
            query = query.Where(x => x.Kind == filter.Kind);
        }

        var transactions = await query
            .OrderByDescending(x => x.TransactionDate)
            .ThenBy(x => x.OriginalDescription)
            .ToListAsync(cancellationToken);

        var accountIds = transactions.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cardIds = transactions.Where(x => x.CreditCardId.HasValue).Select(x => x.CreditCardId!.Value).Distinct().ToList();
        var accounts = await _db.Accounts.Where(x => accountIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var cards = await _db.CreditCards.Where(x => cardIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        return transactions.Select(item => new TransactionDto(
            item.Id,
            item.AccountId,
            item.AccountId is Guid id && accounts.TryGetValue(id, out var accountName) ? accountName : null,
            item.CreditCardId,
            item.CreditCardId is Guid card && cards.TryGetValue(card, out var cardName) ? cardName : null,
            item.TransactionDate,
            item.CompetenceMonth,
            item.OriginalDescription,
            item.Amount,
            item.Currency,
            item.Kind,
            item.Direction,
            item.ReviewStatus,
            item.ImportBatchId)).ToList();
    }
}
