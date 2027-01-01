using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Import;

public static class FinancialNatureRules
{
    public static readonly string[] GenericLearningTokens =
    [
        "PIX",
        "TRANSFERENCIA",
        "PAGAMENTO",
        "COMPRA",
        "DEBITO",
        "MERCADO",
        "ENVIADO",
        "RECEBIDO",
        "TED",
        "DOC",
        "TRANSF",
        "FATURA",
        "CARTAO",
        "DE",
        "DA",
        "DO",
        "PARA"
    ];

    public static bool LooksLikeRefund(string normalized)
        => ContainsAny(normalized, "ESTORNO", "REEMBOLSO");

    public static bool LooksLikeFee(string normalized)
        => ContainsAny(normalized, "TARIFA", "ANUIDADE", "IOF", "JUROS");

    public static bool LooksLikeInvoicePayment(string normalized)
        => ContainsAny(
            normalized,
            "PAGAMENTO FATURA",
            "PAGTO FATURA",
            "PGTO FATURA",
            "PAGAMENTO CARTAO",
            "PAGTO CARTAO",
            "PGTO CARTAO",
            "FATURA CARTAO");

    public static bool LooksLikeInvoiceCreditPayment(string normalized)
        => LooksLikeInvoicePayment(normalized)
            || ContainsAny(
                normalized,
                "PAGAMENTO RECEBIDO",
                "PAGTO RECEBIDO",
                "PGTO RECEBIDO",
                "PAG BOLETO",
                "BOLETO BANCARIO",
                "PAGAMENTO",
                "PAGTO",
                "PGTO");

    public static bool LooksLikeInternalTransfer(string normalized)
        => ContainsAny(normalized, "PIX", "TED", "DOC", "TRANSFERENCIA", "TRANSF ");

    public static bool LooksLikeInvestmentYield(string normalized)
        => ContainsAny(normalized, "RENDIMENTO", "JUROS RECEBID");

    public static bool LooksLikeInvestmentRedemption(string normalized)
        => ContainsAny(normalized, "RESGATE");

    public static bool LooksLikeInvestmentApplication(string normalized)
        => ContainsAny(normalized, "APLICACAO");

    public static bool LooksLikeInvestmentDividend(string normalized)
        => ContainsAny(normalized, "DIVIDENDO", "JCP", "JUROS SOBRE CAPITAL");

    public static bool LooksLikeInvestmentMaturity(string normalized)
        => ContainsAny(normalized, "VENCIMENTO");

    public static bool IsGenericLearningText(string normalized)
    {
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length > 0 && tokens.All(token => GenericLearningTokens.Contains(token, StringComparer.Ordinal));
    }

    public static bool NeedsNatureReview(TransactionKind kind)
        => kind == TransactionKind.Other;

    private static bool ContainsAny(string text, params string[] tokens)
        => tokens.Any(token => text.Contains(token, StringComparison.Ordinal));
}
