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
    bool ManualKind);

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
    IReadOnlySet<Guid> PendingIds);

public static class ExternalContributionCalculator
{
    public static ExternalContributionResult Calculate(
        IReadOnlyList<ContributionMovement> movements,
        IReadOnlyList<ContributionLink> links)
    {
        var byId = movements.ToDictionary(x => x.Id);
        var consumed = new HashSet<Guid>();
        var grossIds = new HashSet<Guid>();
        var redemptionIds = new HashSet<Guid>();
        var pendingIds = new HashSet<Guid>();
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
            var leftInvestment = left.AccountKind == AccountKind.Investment;
            var rightInvestment = right.AccountKind == AccountKind.Investment;
            if (leftInvestment == rightInvestment)
            {
                continue;
            }

            var operating = leftInvestment ? right : left;
            if (operating.Direction == CashDirection.Outflow)
            {
                gross += amount;
                grossIds.Add(operating.Id);
                grossIds.Add(leftInvestment ? left.Id : right.Id);
            }
            else
            {
                redemptions += amount;
                redemptionIds.Add(operating.Id);
                redemptionIds.Add(leftInvestment ? left.Id : right.Id);
            }
        }

        foreach (var movement in movements)
        {
            if (consumed.Contains(movement.Id) || movement.AccountKind is null)
            {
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

                continue;
            }

            if (NeedsContributionReview(movement))
            {
                pendingIds.Add(movement.Id);
            }
        }

        return new ExternalContributionResult(
            gross,
            redemptions,
            gross - redemptions,
            pendingIds.Count > 0,
            pendingIds.Count,
            grossIds,
            redemptionIds,
            pendingIds);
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
}
