namespace FamilyFinance.Core.Cards;

public sealed record InvoiceObligation(
    Guid InvoiceId,
    Guid CreditCardId,
    string CompetenceMonth,
    decimal TotalAmount,
    decimal PaidAmount,
    DateOnly? DueDate);

public sealed record InvoicePaymentCandidate(
    Guid TransactionId,
    Guid? CreditCardId,
    decimal Amount,
    DateOnly Date,
    string? DocumentCompetenceMonth,
    bool FromInvoiceDocument);

public sealed record InvoicePaymentShare(Guid TransactionId, Guid? InvoiceId, decimal Amount, bool Ambiguous);

public static class InvoicePaymentAllocator
{
    public static IReadOnlyList<InvoicePaymentShare> Allocate(
        IReadOnlyList<InvoiceObligation> invoices,
        IReadOnlyList<InvoicePaymentCandidate> payments)
    {
        var remaining = invoices.ToDictionary(x => x.InvoiceId, x => Math.Max(0, x.TotalAmount - x.PaidAmount));
        var byCard = invoices.GroupBy(x => x.CreditCardId).ToDictionary(x => x.Key, x => x.ToList());
        var allocations = new List<InvoicePaymentShare>();

        foreach (var payment in payments.OrderBy(x => x.Date).ThenBy(x => x.TransactionId))
        {
            if (payment.CreditCardId is not Guid cardId || !byCard.TryGetValue(cardId, out var cardInvoices))
            {
                allocations.Add(new InvoicePaymentShare(payment.TransactionId, null, payment.Amount, true));
                continue;
            }

            var leftover = payment.Amount;
            var firstPass = true;

            while (leftover > 0)
            {
                var open = cardInvoices
                    .Where(x => remaining[x.InvoiceId] > 0)
                    .OrderBy(x => x.CompetenceMonth)
                    .ToList();
                if (open.Count == 0)
                {
                    allocations.Add(new InvoicePaymentShare(payment.TransactionId, null, leftover, false));
                    leftover = 0;
                    break;
                }

                var chosen = Choose(payment, open, remaining, leftover, firstPass);
                firstPass = false;
                if (chosen is null)
                {
                    allocations.Add(new InvoicePaymentShare(payment.TransactionId, null, leftover, true));
                    leftover = 0;
                    break;
                }

                var applied = Math.Min(leftover, remaining[chosen.InvoiceId]);
                remaining[chosen.InvoiceId] -= applied;
                leftover -= applied;
                allocations.Add(new InvoicePaymentShare(payment.TransactionId, chosen.InvoiceId, applied, false));
            }
        }

        return allocations;
    }

    private static InvoiceObligation? Choose(
        InvoicePaymentCandidate payment,
        IReadOnlyList<InvoiceObligation> open,
        IReadOnlyDictionary<Guid, decimal> remaining,
        decimal leftover,
        bool firstPass)
    {
        if (firstPass && payment.FromInvoiceDocument && !string.IsNullOrWhiteSpace(payment.DocumentCompetenceMonth))
        {
            var previousMonth = PreviousMonth(payment.DocumentCompetenceMonth);
            var previous = open.Where(x => x.CompetenceMonth == previousMonth).ToList();
            if (previous.Count == 1)
            {
                return previous[0];
            }
        }

        var exact = open.Where(x => remaining[x.InvoiceId] == leftover).ToList();
        if (exact.Count == 1)
        {
            return exact[0];
        }

        if (exact.Count > 1)
        {
            return null;
        }

        if (open.Count == 1)
        {
            return open[0];
        }

        if (!firstPass)
        {
            var older = open.Where(x => remaining[x.InvoiceId] > 0).OrderBy(x => x.CompetenceMonth).ToList();
            return older.Count == 1 ? older[0] : null;
        }

        var dueMatches = open
            .Where(x => x.DueDate is DateOnly due && Math.Abs(due.DayNumber - payment.Date.DayNumber) <= 10)
            .ToList();
        if (dueMatches.Count == 1)
        {
            return dueMatches[0];
        }

        return null;
    }

    private static string PreviousMonth(string competenceMonth)
    {
        if (competenceMonth.Length != 7
            || !int.TryParse(competenceMonth[..4], out var year)
            || !int.TryParse(competenceMonth[5..], out var month))
        {
            return competenceMonth;
        }

        var date = new DateOnly(year, month, 1).AddMonths(-1);
        return $"{date.Year:D4}-{date.Month:D2}";
    }
}
