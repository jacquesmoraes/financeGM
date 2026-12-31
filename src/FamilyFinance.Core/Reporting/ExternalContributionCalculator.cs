using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Core.Reporting;

public sealed record ContributionMovement(
    Guid Id,
    decimal Amount,
    TransactionKind Kind,
    CashDirection Direction,
    Guid? AccountId,
    AccountKind? AccountKind,
    ReviewStatus ReviewStatus,
    string NormalizedDescription,
    bool ManualKind,
    DateOnly TransactionDate);

public sealed record ContributionLink(
    Guid LeftId,
    Guid RightId,
    ReconciliationKind Kind,
    ReconciliationStatus Status,
    decimal Amount);

public sealed record ExternalContributionResult(
    decimal Gross,
    decimal ExternalRedemptions,
    decimal Net,
    bool IsPartial,
    int PendingCount,
    IReadOnlySet<Guid> GrossIds,
    IReadOnlySet<Guid> RedemptionIds,
    IReadOnlySet<Guid> PendingIds,
    int MissingInvestmentDateCount = 0,
    IReadOnlySet<Guid>? MissingInvestmentDateIds = null,
    IReadOnlyDictionary<Guid, decimal>? RecognizedAmounts = null)
{
    public decimal RecognizedAmount(Guid id, decimal fallback) =>
        RecognizedAmounts is not null && RecognizedAmounts.TryGetValue(id, out var amount) ? amount : fallback;
}

public static class ExternalContributionCalculator
{
    public static ExternalContributionResult Calculate(
        IReadOnlyList<ContributionMovement> movements,
        IReadOnlyList<ContributionLink> links,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var byId = movements.ToDictionary(x => x.Id);
        var consumed = new HashSet<Guid>();
        var grossIds = new HashSet<Guid>();
        var redemptionIds = new HashSet<Guid>();
        var pendingIds = new HashSet<Guid>();
        var missingDateIds = new HashSet<Guid>();
        var recognized = new Dictionary<Guid, decimal>();
        decimal gross = 0;
        decimal redemptions = 0;

        foreach (var link in links.Where(x => x.Status == ReconciliationStatus.Confirmed && x.Kind == ReconciliationKind.InternalTransfer))
        {
            if (!byId.TryGetValue(link.LeftId, out var left) || !byId.TryGetValue(link.RightId, out var right))
            {
                continue;
            }

            consumed.Add(left.Id);
            consumed.Add(right.Id);
            var amount = link.Amount > 0 ? link.Amount : Math.Min(left.Amount, right.Amount);
            recognized[left.Id] = recognized.GetValueOrDefault(left.Id) + amount;
            recognized[right.Id] = recognized.GetValueOrDefault(right.Id) + amount;
            var leftInvestment = left.AccountKind == AccountKind.Investment;
            var rightInvestment = right.AccountKind == AccountKind.Investment;
            if (leftInvestment == rightInvestment)
            {
                continue;
            }

            var investment = leftInvestment ? left : right;
            if (!InPeriod(investment.TransactionDate, from, to))
            {
                continue;
            }

            var operating = leftInvestment ? right : left;
            if (operating.Direction == CashDirection.Outflow)
            {
                gross += amount;
                grossIds.Add(operating.Id);
                grossIds.Add(investment.Id);
            }
            else
            {
                redemptions += amount;
                redemptionIds.Add(operating.Id);
                redemptionIds.Add(investment.Id);
            }
        }

        foreach (var movement in movements)
        {
            if (consumed.Contains(movement.Id) || movement.AccountKind is null)
            {
                if (consumed.Contains(movement.Id)
                    && recognized.GetValueOrDefault(movement.Id) < movement.Amount
                    && InPeriod(movement.TransactionDate, from, to))
                {
                    pendingIds.Add(movement.Id);
                }

                continue;
            }

            if (IsInternalPortfolioMove(movement)
                || movement.Kind == TransactionKind.Income
                || FinancialNatureRules.LooksLikeInvestmentYield(movement.NormalizedDescription))
            {
                continue;
            }

            if (IsOperatingAccount(movement.AccountKind) && movement.Kind == TransactionKind.Investment)
            {
                if (!InPeriod(movement.TransactionDate, from, to))
                {
                    continue;
                }

                if (movement.Direction == CashDirection.Outflow)
                {
                    gross += movement.Amount;
                    grossIds.Add(movement.Id);
                }
                else
                {
                    redemptions += movement.Amount;
                    redemptionIds.Add(movement.Id);
                }

                if (!movement.ManualKind)
                {
                    missingDateIds.Add(movement.Id);
                }

                continue;
            }

            if (NeedsContributionReview(movement) && InPeriod(movement.TransactionDate, from, to))
            {
                pendingIds.Add(movement.Id);
            }
        }

        var pendingCount = pendingIds.Count + missingDateIds.Count;
        return new ExternalContributionResult(
            gross,
            redemptions,
            gross - redemptions,
            pendingCount > 0,
            pendingCount,
            grossIds,
            redemptionIds,
            pendingIds,
            missingDateIds.Count,
            missingDateIds,
            recognized);
    }

    public static DateOnly RecognitionDate(ContributionMovement movement, ContributionMovement? counterpart)
    {
        if (movement.AccountKind == AccountKind.Investment)
        {
            return movement.TransactionDate;
        }

        if (counterpart?.AccountKind == AccountKind.Investment)
        {
            return counterpart.TransactionDate;
        }

        return movement.TransactionDate;
    }

    public static bool IsOperatingAccount(AccountKind? kind) =>
        kind is AccountKind.Checking or AccountKind.Savings;

    public static bool IsInternalPortfolioMove(ContributionMovement movement) =>
        movement.AccountKind == AccountKind.Investment
        && (movement.Kind is TransactionKind.Income or TransactionKind.Fee
            || FinancialNatureRules.LooksLikeInvestmentYield(movement.NormalizedDescription)
            || FinancialNatureRules.LooksLikeInvestmentRedemption(movement.NormalizedDescription)
            || FinancialNatureRules.LooksLikeInvestmentApplication(movement.NormalizedDescription));

    public static bool NeedsContributionReview(ContributionMovement movement)
    {
        if (movement.AccountKind is null || IsInternalPortfolioMove(movement))
        {
            return false;
        }

        if (IsOperatingAccount(movement.AccountKind))
        {
            return movement.Kind == TransactionKind.Other
                || movement.ReviewStatus == ReviewStatus.Pending
                    && FinancialNatureRules.LooksLikeInternalTransfer(movement.NormalizedDescription);
        }

        return movement.AccountKind == AccountKind.Investment
            && movement.Kind is TransactionKind.Investment or TransactionKind.Transfer or TransactionKind.Other
            && !movement.ManualKind;
    }

    private static bool InPeriod(DateOnly date, DateOnly? from, DateOnly? to)
        => (from is null || date >= from) && (to is null || date <= to);
}
