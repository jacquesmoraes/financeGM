using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Reporting;

namespace FamilyFinance.Application.Services;

internal static class TransactionQuery
{
    public static IQueryable<Transaction> Apply(
        IQueryable<Transaction> query,
        TransactionFilter filter,
        IReadOnlyList<FinancialAccount> accounts,
        IReadOnlyList<CreditCard> cards,
        IReadOnlyList<Category>? categories = null)
    {
        query = query.Where(x => !x.IsReversed);

        if (filter.From is DateOnly from)
        {
            query = query.Where(x => x.TransactionDate >= from);
        }

        if (filter.To is DateOnly to)
        {
            query = query.Where(x => x.TransactionDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(filter.CompetenceMonth))
        {
            query = query.Where(x => x.CompetenceMonth == filter.CompetenceMonth);
        }

        if (!string.IsNullOrWhiteSpace(filter.CompetenceFrom))
        {
            query = query.Where(x => x.CompetenceMonth.CompareTo(filter.CompetenceFrom) >= 0);
        }

        if (!string.IsNullOrWhiteSpace(filter.CompetenceTo))
        {
            query = query.Where(x => x.CompetenceMonth.CompareTo(filter.CompetenceTo) <= 0);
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

        if (filter.PendingOnly == true)
        {
            query = query.Where(x => x.ReviewStatus == ReviewStatus.Pending);
        }

        if (filter.CategoryId is Guid categoryId)
        {
            var categoryIds = new List<Guid> { categoryId };
            if (categories is not null)
            {
                categoryIds.AddRange(categories.Where(x => x.ParentId == categoryId).Select(x => x.Id));
            }

            query = query.Where(x => x.CategoryId != null && categoryIds.Contains(x.CategoryId.Value));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLower();
            query = query.Where(x => x.OriginalDescription.ToLower().Contains(term)
                || x.NormalizedDescription.ToLower().Contains(term));
        }

        if (filter.InstitutionId is Guid institutionId)
        {
            var accountIds = accounts.Where(x => x.InstitutionId == institutionId).Select(x => x.Id).ToList();
            var cardIds = cards.Where(x => x.InstitutionId == institutionId).Select(x => x.Id).ToList();
            query = query.Where(x =>
                (x.AccountId != null && accountIds.Contains(x.AccountId.Value))
                || (x.CreditCardId != null && cardIds.Contains(x.CreditCardId.Value)));
        }

        if (filter.HolderUserId is Guid holderId)
        {
            var accountIds = accounts
                .Where(x => x.Ownership == AccountOwnership.Joint || x.OwnerUserId == holderId)
                .Select(x => x.Id)
                .ToList();
            var cardIds = cards.Where(x => x.HolderUserId == holderId).Select(x => x.Id).ToList();
            query = query.Where(x =>
                x.HolderUserId == holderId
                || (x.AccountId != null && accountIds.Contains(x.AccountId.Value))
                || (x.CreditCardId != null && cardIds.Contains(x.CreditCardId.Value)));
        }

        if (string.Equals(filter.CashFlow, "Income", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.Kind == TransactionKind.Income);
        }
        else if (string.Equals(filter.CashFlow, "Expense", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.Kind == TransactionKind.Expense || x.Kind == TransactionKind.Fee || x.Kind == TransactionKind.Refund);
        }
        else if (string.Equals(filter.CashFlow, "Contribution", StringComparison.OrdinalIgnoreCase)
            || string.Equals(filter.CashFlow, "GrossContribution", StringComparison.OrdinalIgnoreCase)
            || string.Equals(filter.CashFlow, "ExternalRedemption", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.AccountId != null);
        }
        else if (string.Equals(filter.CashFlow, "CardExpense", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.CreditCardId != null
                && (x.Kind == TransactionKind.Expense || x.Kind == TransactionKind.Fee || x.Kind == TransactionKind.Refund));
        }

        return query;
    }

    public static MovementSlice ToSlice(Transaction item) =>
        new(item.TransactionDate, item.CompetenceMonth, item.Amount, item.Kind, item.Direction, item.AccountId, item.CreditCardId, item.CategoryId);
}
