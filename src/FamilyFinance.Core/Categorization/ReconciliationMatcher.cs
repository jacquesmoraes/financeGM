using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Core.Categorization;

public sealed record ReconciliationCandidate(
    Guid Id,
    Guid? AccountId,
    Guid? CreditCardId,
    DateOnly Date,
    decimal Amount,
    TransactionKind Kind,
    CashDirection Direction,
    string NormalizedDescription = "",
    AccountKind? AccountKind = null);

public sealed record ReconciliationSuggestion(
    Guid LeftTransactionId,
    Guid RightTransactionId,
    ReconciliationKind Kind,
    decimal Confidence,
    decimal Amount);

public static class ReconciliationMatcher
{
    public static IReadOnlyList<ReconciliationSuggestion> Suggest(IReadOnlyList<ReconciliationCandidate> transactions)
    {
        var suggestions = new List<ReconciliationSuggestion>();
        var used = new HashSet<Guid>();

        foreach (var payment in transactions.Where(IsCardInvoicePayment))
        {
            var candidates = transactions
                .Where(item => item.AccountId is not null
                    && item.Direction == CashDirection.Outflow
                    && item.Amount == payment.Amount
                    && Math.Abs(item.Date.DayNumber - payment.Date.DayNumber) <= 7
                    && !used.Contains(item.Id)
                    && item.Id != payment.Id
                    && (item.Kind is TransactionKind.InvoicePayment or TransactionKind.Other or TransactionKind.Expense
                        || FinancialNatureRules.LooksLikeInvoicePayment(item.NormalizedDescription)))
                .OrderBy(item => Math.Abs(item.Date.DayNumber - payment.Date.DayNumber))
                .ToList();

            if (candidates.Count != 1)
            {
                continue;
            }

            var match = candidates[0];
            suggestions.Add(new ReconciliationSuggestion(match.Id, payment.Id, ReconciliationKind.InvoicePayment, 0.86m, payment.Amount));
            used.Add(match.Id);
            used.Add(payment.Id);
        }

        var accountMoves = transactions.Where(x => x.AccountId is not null && !used.Contains(x.Id)).ToList();
        foreach (var outflow in accountMoves.Where(x => x.Direction == CashDirection.Outflow))
        {
            if (used.Contains(outflow.Id))
            {
                continue;
            }

            var matches = accountMoves
                .Where(item => item.Direction == CashDirection.Inflow
                    && item.AccountId != outflow.AccountId
                    && item.Amount == outflow.Amount
                    && Math.Abs(item.Date.DayNumber - outflow.Date.DayNumber) <= 3
                    && !used.Contains(item.Id)
                    && (FinancialNatureRules.LooksLikeInternalTransfer(outflow.NormalizedDescription)
                        || FinancialNatureRules.LooksLikeInternalTransfer(item.NormalizedDescription)
                        || outflow.AccountKind == AccountKind.Investment
                        || item.AccountKind == AccountKind.Investment
                        || outflow.Kind is TransactionKind.Transfer or TransactionKind.Other
                        || item.Kind is TransactionKind.Transfer or TransactionKind.Other or TransactionKind.Investment))
                .OrderBy(item => Math.Abs(item.Date.DayNumber - outflow.Date.DayNumber))
                .ToList();
            if (matches.Count != 1)
            {
                continue;
            }

            var match = matches[0];
            suggestions.Add(new ReconciliationSuggestion(outflow.Id, match.Id, ReconciliationKind.InternalTransfer, 0.82m, outflow.Amount));
            used.Add(outflow.Id);
            used.Add(match.Id);
        }

        return suggestions;
    }

    private static bool IsCardInvoicePayment(ReconciliationCandidate transaction)
        => transaction.CreditCardId is not null
            && (transaction.Kind == TransactionKind.InvoicePayment
                || (transaction.Kind == TransactionKind.Other
                    && FinancialNatureRules.LooksLikeInvoiceCreditPayment(transaction.NormalizedDescription)));
}
