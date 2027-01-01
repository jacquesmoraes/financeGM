using FamilyFinance.Core.Categorization;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.UnitTests;

public sealed class CategorizationEngineTests
{
    [Fact]
    public void Stable_key_drops_date_time_and_tax_id()
    {
        Assert.Equal(
            "PIX - ENVIADO - LOJA TESTE",
            DescriptionNormalizer.StableKey("Pix - Enviado - 01/11 12:18 Loja Teste"));
        Assert.Equal(
            "RECEBIMENTO DE PROVENTOS - EMPRESA TESTE",
            DescriptionNormalizer.StableKey("Recebimento de Proventos - 12.345.678/0001-90 Empresa Teste"));
        Assert.Equal(
            "PIX - RECEBIDO - PESSOA TESTE",
            DescriptionNormalizer.StableKey("Pix - Recebido - 02/12 08:01 12345678901 Pessoa Teste"));
        Assert.Equal(
            "PIX - ENVIADO - PESSOA TESTE",
            DescriptionNormalizer.StableKey("Pix - Enviado - 03/12 09:10 123/456 Pessoa Teste"));
    }

    [Fact]
    public void Dated_rule_matches_same_merchant_on_another_day()
    {
        var category = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("Pix - Enviado - 03/12 09:10 Loja Teste", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [new CategorizationRuleSpec(Guid.NewGuid(), category, "Pix - Enviado - 01/11 12:18 Loja Teste", RuleMatchType.Contains, 100, true, null, null, null, null)],
            [],
            []);

        Assert.Equal(category, result.CategoryId);
        Assert.Equal(CategorizationSource.UserRule, result.Source);
        Assert.Equal(TransactionKind.Other, result.Kind);
        Assert.True(result.NeedsReview);
    }

    [Fact]
    public void Rule_kind_override_keeps_pix_as_expense()
    {
        var category = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("Pix - Enviado - 03/12 09:10 Loja Teste", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [new CategorizationRuleSpec(Guid.NewGuid(), category, "PIX - ENVIADO - LOJA TESTE", RuleMatchType.Contains, 100, true, null, null, null, TransactionKind.Expense)],
            [],
            []);

        Assert.Equal(category, result.CategoryId);
        Assert.Equal(TransactionKind.Expense, result.Kind);
        Assert.Equal(CategorizationSource.UserRule, result.Source);
        Assert.False(result.NeedsReview);
    }

    [Fact]
    public void Rule_matches_pix_after_slash_id_changes()
    {
        var category = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("Pix - Enviado - 03/12 09:10 654/321 Pessoa Teste", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [new CategorizationRuleSpec(Guid.NewGuid(), category, "PIX - ENVIADO - 123/456 PESSOA TESTE", RuleMatchType.Contains, 100, true, null, null, null, TransactionKind.Expense)],
            [],
            []);

        Assert.Equal(category, result.CategoryId);
        Assert.Equal(TransactionKind.Expense, result.Kind);
        Assert.False(result.NeedsReview);
    }

    [Fact]
    public void Learned_description_matches_after_date_changes()
    {
        var category = Guid.NewGuid();
        var result = CategorizationEngine.Categorize(
            Input("Compra com Cartao - 04/12 18:22 Mercado Teste", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [],
            [],
            [new LearnedDescriptionSpec("COMPRA COM CARTAO - 01/11 10:00 MERCADO TESTE", category)]);

        Assert.Equal(category, result.CategoryId);
        Assert.Equal(CategorizationSource.ExactDescription, result.Source);
    }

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
    public void Unknown_income_does_not_require_category()
    {
        var result = CategorizationEngine.Categorize(
            Input("CASHBACK", TransactionKind.Income, FinancialDocumentType.BankStatement),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Income, result.Kind);
        Assert.Null(result.CategoryId);
        Assert.False(result.NeedsReview);
        Assert.False(CategorizationEngine.EffectiveNeedsCategoryReview(TransactionKind.Income, null, true));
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
    public void Unique_statement_boleto_outflow_pairs_with_card_payment()
    {
        var outflow = new ReconciliationCandidate(Guid.NewGuid(), Guid.NewGuid(), null, new DateOnly(2026, 10, 1), 200m, TransactionKind.Expense, CashDirection.Outflow, "PAGAMENTO DE BOLETO - BANCO TESTE");
        var payment = new ReconciliationCandidate(Guid.NewGuid(), null, Guid.NewGuid(), new DateOnly(2026, 10, 1), 200m, TransactionKind.Other, CashDirection.Inflow, "PAG BOLETO BANCARIO");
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
    public void Invoice_boleto_credit_stays_invoice_payment()
    {
        var result = CategorizationEngine.Categorize(
            Input("PAG BOLETO BANCARIO", TransactionKind.InvoicePayment, FinancialDocumentType.CreditCardInvoice),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.InvoicePayment, result.Kind);
    }

    [Fact]
    public void Statement_boleto_payment_is_not_treated_as_invoice_payment()
    {
        var result = CategorizationEngine.Categorize(
            Input("PAGAMENTO DE BOLETO - EMPRESA TESTE", TransactionKind.Expense, FinancialDocumentType.BankStatement),
            [],
            [],
            []);
        Assert.Equal(TransactionKind.Expense, result.Kind);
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
