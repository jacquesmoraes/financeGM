using FamilyFinance.Core.Cards;
using FamilyFinance.Core.Closing;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.UnitTests;

public sealed class CardInvoiceTests
{
    [Fact]
    public void Purchase_after_closing_day_moves_to_next_invoice()
    {
        Assert.Equal("2026-01", InvoiceCompetence.ForPurchase(new DateOnly(2026, 1, 10), 10).ToString());
        Assert.Equal("2026-02", InvoiceCompetence.ForPurchase(new DateOnly(2026, 1, 15), 10).ToString());
        Assert.Equal(new DateOnly(2026, 2, 17), InvoiceCompetence.DueDate("2026-02", 10, 17));
        Assert.Equal(new DateOnly(2026, 3, 5), InvoiceCompetence.DueDate("2026-02", 25, 5));
    }

    [Fact]
    public void Installment_parser_reads_trailing_and_labeled_markers()
    {
        var trailing = InstallmentParser.Parse("LOJA ABC 1/3");
        Assert.NotNull(trailing);
        Assert.Equal(1, trailing!.Number);
        Assert.Equal(3, trailing.Total);

        var labeled = InstallmentParser.Parse("PARC 2 DE 10 MERCADO");
        Assert.NotNull(labeled);
        Assert.Equal(2, labeled!.Number);
        Assert.Equal(10, labeled.Total);

        Assert.Null(InstallmentParser.Parse("PADARIA 15/01"));
    }

    [Fact]
    public void Installment_parser_reads_marker_in_the_middle_of_the_description()
    {
        var embedded = InstallmentParser.Parse("LOJA CENTRO 05/05 BAIRRO");
        Assert.NotNull(embedded);
        Assert.Equal(5, embedded!.Number);
        Assert.Equal(5, embedded.Total);
        Assert.Contains("BAIRRO", embedded.Stem, StringComparison.Ordinal);

        Assert.Null(InstallmentParser.Parse("COMPRA 18/07/2026"));
        Assert.Equal("LOJA CENTRO BAIRRO", InstallmentParser.Stem("LOJA CENTRO 04/05 BAIRRO"));
    }

    [Fact]
    public void Invoice_reference_sets_competence_to_the_invoice_month()
    {
        Assert.Equal("2026-12", InvoiceCompetence.ForInvoice(new DateOnly(2026, 12, 10), null, null).ToString());
        Assert.Equal("2026-12", InvoiceCompetence.ForInvoice(new DateOnly(2027, 1, 5), 24, 5).ToString());
    }

    [Fact]
    public void Independent_installment_purchases_are_not_merged_by_amount()
    {
        var cardId = Guid.NewGuid();
        var plans = InstallmentPlanGrouper.Group(
        [
            Candidate(cardId, 1, new DateOnly(2026, 1, 5), "2026-01"),
            Candidate(cardId, 1, new DateOnly(2026, 1, 8), "2026-01")
        ]);

        Assert.Equal(2, plans.Count);
        Assert.All(plans, plan => Assert.Single(plan.Posted));
    }

    [Fact]
    public void Sequential_installments_of_the_same_purchase_share_a_plan()
    {
        var cardId = Guid.NewGuid();
        var plans = InstallmentPlanGrouper.Group(
        [
            Candidate(cardId, 1, new DateOnly(2026, 1, 5), "2026-01"),
            Candidate(cardId, 2, new DateOnly(2026, 2, 5), "2026-02")
        ]);

        var plan = Assert.Single(plans);
        Assert.Equal(2, plan.Posted.Count);
        Assert.False(plan.NeedsReview);
        Assert.False(plan.NeedsReview);
    }

    [Fact]
    public void Invoice_document_payment_prefers_previous_unpaid_invoice()
    {
        var cardId = Guid.NewGuid();
        var november = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-11", 100m, 0, new DateOnly(2026, 11, 17));
        var december = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-12", 40m, 0, new DateOnly(2026, 12, 17));
        var paymentId = Guid.NewGuid();

        var allocation = Assert.Single(InvoicePaymentAllocator.Allocate(
            [november, december],
            [new InvoicePaymentCandidate(paymentId, cardId, 100m, new DateOnly(2026, 12, 10), "2026-12", true)]));

        Assert.Equal(november.InvoiceId, allocation.InvoiceId);
        Assert.Equal(100m, allocation.Amount);
        Assert.False(allocation.Ambiguous);
    }

    [Fact]
    public void Payment_above_open_balance_leaves_the_remainder_unallocated()
    {
        var cardId = Guid.NewGuid();
        var invoice = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-12", 100m, 0, new DateOnly(2026, 12, 17));
        var paymentId = Guid.NewGuid();

        var allocations = InvoicePaymentAllocator.Allocate(
            [invoice],
            [new InvoicePaymentCandidate(paymentId, cardId, 150m, new DateOnly(2026, 12, 17), null, false)]);

        Assert.Equal(2, allocations.Count);
        Assert.Contains(allocations, x => x.InvoiceId == invoice.InvoiceId && x.Amount == 100m && !x.Ambiguous);
        Assert.Contains(allocations, x => x.InvoiceId is null && x.Amount == 50m && !x.Ambiguous);
    }

    [Fact]
    public void Leftover_payment_moves_to_the_next_unambiguous_invoice()
    {
        var cardId = Guid.NewGuid();
        var november = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-11", 100m, 0, new DateOnly(2026, 11, 17));
        var december = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-12", 40m, 0, new DateOnly(2026, 12, 17));
        var paymentId = Guid.NewGuid();

        var allocations = InvoicePaymentAllocator.Allocate(
            [november, december],
            [new InvoicePaymentCandidate(paymentId, cardId, 140m, new DateOnly(2026, 12, 10), "2026-12", true)]);

        Assert.Contains(allocations, x => x.InvoiceId == november.InvoiceId && x.Amount == 100m);
        Assert.Contains(allocations, x => x.InvoiceId == december.InvoiceId && x.Amount == 40m);
    }

    [Fact]
    public void Ambiguous_payment_stays_unallocated()
    {
        var cardId = Guid.NewGuid();
        var november = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-11", 80m, 0, new DateOnly(2026, 11, 17));
        var december = new InvoiceObligation(Guid.NewGuid(), cardId, "2026-12", 80m, 0, new DateOnly(2026, 12, 17));

        var allocation = Assert.Single(InvoicePaymentAllocator.Allocate(
            [november, december],
            [new InvoicePaymentCandidate(Guid.NewGuid(), cardId, 50m, new DateOnly(2026, 12, 1), null, false)]));

        Assert.Null(allocation.InvoiceId);
        Assert.Equal(50m, allocation.Amount);
        Assert.True(allocation.Ambiguous);
    }

    [Fact]
    public void Later_independent_installment_does_not_join_an_old_incomplete_plan()
    {
        var cardId = Guid.NewGuid();
        var plans = InstallmentPlanGrouper.Group(
        [
            Candidate(cardId, 3, new DateOnly(2026, 1, 5), "2026-01"),
            Candidate(cardId, 1, new DateOnly(2026, 7, 5), "2026-07")
        ]);

        Assert.Equal(2, plans.Count);
        Assert.All(plans, plan => Assert.Single(plan.Posted));
    }

    [Fact]
    public void Sequential_installments_require_matching_competence_and_dates()
    {
        var cardId = Guid.NewGuid();
        var plans = InstallmentPlanGrouper.Group(
        [
            Candidate(cardId, 1, new DateOnly(2026, 2, 5), "2026-02"),
            Candidate(cardId, 2, new DateOnly(2026, 1, 20), "2026-03")
        ]);

        Assert.Equal(2, plans.Count);
        Assert.All(plans, plan => Assert.Single(plan.Posted));
    }

    [Fact]
    public void Invoice_total_is_checked_when_charges_match_and_previous_invoice_was_paid()
    {
        Assert.True(InvoiceCoverage.TotalIsChecked(150m, 150m, 200m, 200m, null, true));
        Assert.False(InvoiceCoverage.TotalIsChecked(180m, 150m, 200m, 200m, null, true));
        Assert.True(InvoiceCoverage.TotalIsChecked(150m, 150m, 200m, 200m, 200m, true));
        Assert.False(InvoiceCoverage.TotalIsChecked(150m, 150m, 50m, 200m, 200m, true));
    }

    [Fact]
    public void Invoice_lines_separate_charges_from_credits()
    {
        var lines = new (TransactionKind Kind, CashDirection Direction, decimal Amount)[]
        {
            (TransactionKind.Expense, CashDirection.Outflow, 120m),
            (TransactionKind.Fee, CashDirection.Outflow, 30m),
            (TransactionKind.Other, CashDirection.Inflow, 200m)
        };

        Assert.Equal(150m, InvoiceCoverage.Charges(lines));
        Assert.Equal(200m, InvoiceCoverage.Credits(lines));
    }

    private static InstallmentCandidate Candidate(Guid cardId, int number, DateOnly date, string competence)
        => new(Guid.NewGuid(), cardId, "LOJA ABC", number, 3, 30m, date, competence, null, null);
}
