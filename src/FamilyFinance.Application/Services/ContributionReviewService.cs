using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class ContributionReviewService
{
    private readonly IAppDbContext _db;

    public ContributionReviewService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var accounts = await _db.Accounts.ToDictionaryAsync(x => x.Id, cancellationToken);
        var transactions = await _db.Transactions.Where(x => !x.IsReversed && x.AccountId != null).ToListAsync(cancellationToken);
        var links = await _db.TransactionReconciliations
            .Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer)
            .ToListAsync(cancellationToken);
        var movements = transactions.Select(x => ToMovement(x, accounts)).ToList();
        var result = ExternalContributionCalculator.Calculate(
            movements,
            links.Select(x => new ContributionLink(x.LeftTransactionId, x.RightTransactionId, x.Kind, x.Status, x.Amount)).ToList());

        var now = DateTimeOffset.UtcNow;
        var changed = false;
        foreach (var transaction in transactions)
        {
            if (!result.PendingIds.Contains(transaction.Id) || transaction.ManualKind)
            {
                continue;
            }

            if (transaction.ReviewStatus != ReviewStatus.Pending)
            {
                transaction.ReviewStatus = ReviewStatus.Pending;
                transaction.UpdatedAt = now;
                changed = true;
            }
        }

        if (changed)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public static ContributionMovement ToMovement(Transaction transaction, IReadOnlyDictionary<Guid, FinancialAccount> accounts)
    {
        AccountKind? kind = null;
        if (transaction.AccountId is Guid accountId && accounts.TryGetValue(accountId, out var account))
        {
            kind = account.Kind;
        }

        return new ContributionMovement(
            transaction.Id,
            transaction.Amount,
            transaction.Kind,
            transaction.Direction,
            transaction.AccountId,
            kind,
            transaction.ReviewStatus,
            transaction.NormalizedDescription,
            transaction.ManualKind,
            transaction.TransactionDate);
    }
}
