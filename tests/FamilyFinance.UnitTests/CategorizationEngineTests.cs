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
        var outflow = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 10), 200m, TransactionKind.InvoicePayment, CashDirection.Outflow, "PAGAMENTO FATURA");
        var payment = new ReconciliationCandidate(Guid.NewGuid(), null, Guid.NewGuid(), new DateOnly(2026, 1, 11), 200m, TransactionKind.InvoicePayment, CashDirection.Inflow, "PAGAMENTO RECEBIDO");
        var suggestions = ReconciliationMatcher.Suggest([outflow, payment]);
        Assert.Single(suggestions);
        Assert.Equal(ReconciliationKind.InvoicePayment, suggestions[0].Kind);
    }

    [Fact]
    public void Generic_pix_on_statement_stays_unresolved()
    {
        var result = CategorizationEngine.Categorize(
            Input("PIX ENVIADO", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Other, result.Kind);
        Assert.True(result.NeedsReview);
    }

    [Fact]
    public void Invoice_refund_is_not_treated_as_payment()
    {
        var result = CategorizationEngine.Categorize(
            Input("ESTORNO COMPRA", TransactionKind.InvoicePayment, FinancialDocumentType.CreditCardInvoice),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Refund, result.Kind);
    }

    [Fact]
    public void Invoice_unknown_credit_stays_pending()
    {
        var result = CategorizationEngine.Categorize(
            Input("CREDITO LOJA", TransactionKind.InvoicePayment, FinancialDocumentType.CreditCardInvoice),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Other, result.Kind);
        Assert.True(result.NeedsReview);
    }

    [Fact]
    public void Generic_pix_is_not_learned_from_merchant()
    {
        var category = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("PIX ENVIADO", TransactionKind.Other, FinancialDocumentType.BankStatement),
            [],
            [new MerchantSpec(Guid.NewGuid(), "PIX ENVIADO", category)],
            [new LearnedDescriptionSpec("PIX ENVIADO", category)]);
        Assert.Null(result.CategoryId);
    }

    [Fact]
    public void Scoped_rule_does_not_classify_another_account()
    {
        var category = Guid.NewGuid();
        var account = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            new CategorizationInput("PADARIA", "PADARIA", TransactionKind.Expense, FinancialDocumentType.BankStatement, null, Guid.NewGuid(), null),
            [new CategorizationRuleSpec(Guid.NewGuid(), category, "PADARIA", RuleMatchType.Contains, 90, true, null, account, null, null)],
            [],
            []);
        Assert.Null(result.CategoryId);
    }

    [Fact]
    public void Ambiguous_internal_transfer_is_not_suggested()
    {
        var outflow = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 10), 150m, TransactionKind.Other, CashDirection.Outflow, "PIX ENVIADO");
        var first = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 10), 150m, TransactionKind.Other, CashDirection.Inflow, "PIX RECEBIDO");
        var second = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 1, 11), 150m, TransactionKind.Other, CashDirection.Inflow, "PIX RECEBIDO");
        Assert.Empty(ReconciliationMatcher.Suggest([outflow, first, second]));
    }

    [Fact]
    public void Statement_invoice_payment_keywords_are_classified()
    {
        var result = CategorizationEngine.Categorize(
            Input("PAGAMENTO FATURA CARTAO", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.InvoicePayment, result.Kind);
    }

    private static CategorizationInput Input(
        string description,
        TransactionKind kind = TransactionKind.Expense,
        FinancialDocumentType documentType = FinancialDocumentType.CreditCardInvoice)
        => new(description, description, kind, documentType, null, null, null);
}
