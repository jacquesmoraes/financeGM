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
}
