using FamilyFinance.Core.Cards;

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
        Assert.False(allocation.Ambiguous);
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
        Assert.True(allocation.Ambiguous);
    }

    private static InstallmentCandidate Candidate(Guid cardId, int number, DateOnly date, string competence)
        => new(Guid.NewGuid(), cardId, "LOJA ABC", number, 3, 30m, date, competence, null, null);
}
