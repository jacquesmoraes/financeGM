using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.UnitTests;

public sealed class CategorizationEngineTests
{
    [Fact]
    public void User_rule_has_priority_over_merchant()
    {
        var ruleCategory = Guid.NewGuid();
        var merchantCategory = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("COMPRA SMART MERCADO"),
            [new CategorizationRuleSpec(Guid.NewGuid(), ruleCategory, "SMART MERCADO", RuleMatchType.Contains, 90, true, null, null, null, null)],
            [new MerchantSpec(Guid.NewGuid(), "SMART MERCADO", merchantCategory)],
            []);

        Assert.Equal(ruleCategory, result.CategoryId);
        Assert.Equal(CategorizationSource.UserRule, result.Source);
        Assert.False(result.NeedsReview);
    }

    [Fact]
    public void Unknown_expense_stays_pending_review()
    {
        var result = CategorizationEngine.Categorize(Input("LANCAMENTO AVULSO"), [], [], []);
        Assert.Null(result.CategoryId);
        Assert.True(result.NeedsReview);
    }

    [Fact]
    public void Investment_document_is_classified_as_investment()
    {
        var result = CategorizationEngine.Categorize(
            Input("APLICACAO", TransactionKind.Expense, FinancialDocumentType.InvestmentMovements),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Investment, result.Kind);
        Assert.False(result.NeedsReview);
    }

    [Fact]
    public void Same_description_on_different_dates_has_distinct_fingerprints()
    {
        var workspaceId = Guid.NewGuid();
        var cardId = Guid.NewGuid();
        var first = TransactionFingerprint.Create(workspaceId, null, cardId, new DateOnly(2026, 10, 29), 20m, "OPENAI CHATGPT", null);
        var second = TransactionFingerprint.Create(workspaceId, null, cardId, new DateOnly(2026, 11, 19), 20m, "OPENAI CHATGPT", null);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Invoice_payment_pair_is_suggested()
    {
        var outflow = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 10), 200m, TransactionKind.Expense, CashDirection.Outflow);
        var payment = new ReconciliationCandidate(Guid.NewGuid(), null, Guid.NewGuid(), new DateOnly(2026, 1, 11), 200m, TransactionKind.InvoicePayment, CashDirection.Inflow);
        var suggestions = ReconciliationMatcher.Suggest([outflow, payment]);
        Assert.Single(suggestions);
        Assert.Equal(ReconciliationKind.InvoicePayment, suggestions[0].Kind);
    }

    private static CategorizationInput Input(
        string description,
        TransactionKind kind = TransactionKind.Expense,
        FinancialDocumentType documentType = FinancialDocumentType.CreditCardInvoice)
        => new(description, description, kind, documentType, null, null, null);
}
