namespace FamilyFinance.Core.Cards;

public sealed record InstallmentCandidate(
    Guid TransactionId,
    Guid CreditCardId,
    string Stem,
    int Number,
    int Total,
    decimal Amount,
    DateOnly Date,
    string CompetenceMonth,
    string? ExternalId,
    Guid? DocumentId);

public sealed record InstallmentPlanDraft(
    Guid CreditCardId,
    string Stem,
    int Total,
    decimal TypicalAmount,
    DateOnly PurchaseDate,
    string FirstCompetenceMonth,
    bool NeedsReview,
    IReadOnlyList<InstallmentCandidate> Posted);

public static class InstallmentPlanGrouper
{
    public const decimal AmountTolerance = 0.05m;

    public static IReadOnlyList<InstallmentPlanDraft> Group(IReadOnlyList<InstallmentCandidate> candidates)
    {
        var plans = new List<MutablePlan>();
        foreach (var candidate in candidates
            .OrderBy(x => x.Date)
            .ThenBy(x => x.Number)
            .ThenBy(x => x.TransactionId))
        {
            var matches = plans
                .Where(plan => plan.CreditCardId == candidate.CreditCardId
                    && plan.Stem == candidate.Stem
                    && plan.Total == candidate.Total
                    && !plan.Numbers.Contains(candidate.Number)
                    && AmountsClose(plan.TypicalAmount, candidate.Amount)
                    && FitsSequence(plan.Posted, candidate))
                .ToList();

            if (matches.Count == 1)
            {
                matches[0].Add(candidate);
                continue;
            }

            var plan = new MutablePlan(candidate);
            if (matches.Count > 1)
            {
                plan.NeedsReview = true;
                foreach (var match in matches)
                {
                    match.NeedsReview = true;
                }
            }

            plans.Add(plan);
        }

        return plans.Select(x => x.ToDraft()).ToList();
    }

    public static bool AmountsClose(decimal left, decimal right)
        => Math.Abs(left - right) <= AmountTolerance;

    public static bool FitsSequence(InstallmentPlanDraft plan, InstallmentCandidate candidate)
        => FitsSequence(plan.Posted, candidate);

    private static bool FitsSequence(IReadOnlyList<InstallmentCandidate> posted, InstallmentCandidate candidate)
    {
        if (posted.Count == 0)
        {
            return true;
        }

        var anchor = posted.OrderBy(x => x.Number).ThenBy(x => x.Date).First();
        var expected = InvoiceCompetence.AddMonths(anchor.CompetenceMonth, candidate.Number - anchor.Number);
        if (!string.Equals(candidate.CompetenceMonth, expected, StringComparison.Ordinal))
        {
            return false;
        }

        var earlier = posted.Where(x => x.Number < candidate.Number).OrderByDescending(x => x.Number).FirstOrDefault();
        if (earlier is not null && candidate.Date < earlier.Date)
        {
            return false;
        }

        var later = posted.Where(x => x.Number > candidate.Number).OrderBy(x => x.Number).FirstOrDefault();
        return later is null || candidate.Date <= later.Date;
    }

    private sealed class MutablePlan
    {
        public MutablePlan(InstallmentCandidate first)
        {
            CreditCardId = first.CreditCardId;
            Stem = first.Stem;
            Total = first.Total;
            TypicalAmount = first.Amount;
            PurchaseDate = first.Date;
            FirstCompetenceMonth = first.CompetenceMonth;
            Add(first);
        }

        public Guid CreditCardId { get; }
        public string Stem { get; }
        public int Total { get; }
        public decimal TypicalAmount { get; private set; }
        public DateOnly PurchaseDate { get; }
        public string FirstCompetenceMonth { get; }
        public bool NeedsReview { get; set; }
        public HashSet<int> Numbers { get; } = [];
        public List<InstallmentCandidate> Posted { get; } = [];

        public void Add(InstallmentCandidate candidate)
        {
            Posted.Add(candidate);
            Numbers.Add(candidate.Number);
            TypicalAmount = Posted.Average(x => x.Amount);
        }

        public InstallmentPlanDraft ToDraft()
            => new(
                CreditCardId,
                Stem,
                Total,
                Math.Round(TypicalAmount, 2),
                PurchaseDate,
                FirstCompetenceMonth,
                NeedsReview,
                Posted);
    }
}
