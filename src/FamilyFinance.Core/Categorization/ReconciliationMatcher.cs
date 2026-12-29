using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Categorization;

public sealed record ReconciliationCandidate(
    Guid Id,
    Guid? AccountId,
    Guid? CreditCardId,
    DateOnly Date,
    decimal Amount,
    TransactionKind Kind,
    CashDirection Direction);

public sealed record ReconciliationSuggestion(
    Guid LeftTransactionId,
    Guid RightTransactionId,
    ReconciliationKind Kind,
    decimal Confidence);

public static class ReconciliationMatcher
{
    public static IReadOnlyList<ReconciliationSuggestion> Suggest(IReadOnlyList<ReconciliationCandidate> transactions)
    {
        var suggestions = new List<ReconciliationSuggestion>();
        var used = new HashSet<Guid>();

        foreach (var payment in transactions.Where(x => x.Kind == TransactionKind.InvoicePayment && x.CreditCardId is not null))
        {
            var match = transactions
                .Where(item => item.AccountId is not null
                    && item.Direction == CashDirection.Outflow
                    && item.Amount == payment.Amount
                    && Math.Abs(item.Date.DayNumber - payment.Date.DayNumber) <= 7
                    && !used.Contains(item.Id)
                    && item.Id != payment.Id)
                .OrderBy(item => Math.Abs(item.Date.DayNumber - payment.Date.DayNumber))
                .FirstOrDefault();
            if (match is null)
            {
                continue;
            }

            suggestions.Add(new ReconciliationSuggestion(match.Id, payment.Id, ReconciliationKind.InvoicePayment, 0.86m));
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

            var match = accountMoves
                .Where(item => item.Direction == CashDirection.Inflow
                    && item.AccountId != outflow.AccountId
                    && item.Amount == outflow.Amount
                    && Math.Abs(item.Date.DayNumber - outflow.Date.DayNumber) <= 3
                    && !used.Contains(item.Id))
                .OrderBy(item => Math.Abs(item.Date.DayNumber - outflow.Date.DayNumber))
                .FirstOrDefault();
            if (match is null)
            {
                continue;
            }

            suggestions.Add(new ReconciliationSuggestion(outflow.Id, match.Id, ReconciliationKind.InternalTransfer, 0.82m));
            used.Add(outflow.Id);
            used.Add(match.Id);
        }

        return suggestions;
    }
}
