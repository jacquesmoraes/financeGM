namespace FamilyFinance.Core.Closing;

public sealed record MonthlyCloseReadiness(
    int ExpectedDocumentCount,
    int ImportedExpectedDocumentCount,
    int PendingReviewCount,
    int DivergenceCount,
    int UninterpretedDocumentCount,
    int PendingDuplicateCount,
    int UnreconciledCount,
    int TransactionCount,
    int CategorizedCount,
    int CategorizableCount = 0);

public static class MonthlyCloseRules
{
    public static bool DocumentsChecked(MonthlyCloseReadiness readiness) =>
        readiness.ExpectedDocumentCount > 0
        && readiness.ImportedExpectedDocumentCount >= readiness.ExpectedDocumentCount;

    public static bool CanClose(MonthlyCloseReadiness readiness) =>
        DocumentsChecked(readiness)
        && readiness.PendingReviewCount == 0
        && readiness.DivergenceCount == 0
        && readiness.UninterpretedDocumentCount == 0
        && readiness.PendingDuplicateCount == 0
        && readiness.UnreconciledCount == 0;

    public static decimal CoveragePercent(MonthlyCloseReadiness readiness) =>
        Percent(readiness.ImportedExpectedDocumentCount, readiness.ExpectedDocumentCount);

    public static decimal CategorizedPercent(MonthlyCloseReadiness readiness) =>
        readiness.CategorizableCount > 0
            ? Percent(readiness.CategorizedCount, readiness.CategorizableCount)
            : readiness.TransactionCount <= 0 ? 0 : 100;

    public static string? BlockReason(MonthlyCloseReadiness readiness)
    {
        if (readiness.ExpectedDocumentCount == 0)
        {
            return "Cadastre contas e cartões para definir os documentos esperados do mês.";
        }

        if (!DocumentsChecked(readiness))
        {
            return "O mês só pode ser fechado depois que os documentos esperados forem conferidos.";
        }

        if (readiness.PendingReviewCount > 0)
        {
            return "Ainda há lançamentos pendentes de revisão.";
        }

        if (readiness.DivergenceCount > 0)
        {
            return "Há divergências de saldo ou inconsistências pendentes.";
        }

        if (readiness.UninterpretedDocumentCount > 0)
        {
            return "Há documentos sem interpretação completa.";
        }

        if (readiness.PendingDuplicateCount > 0)
        {
            return "Há duplicidades pendentes de conferência.";
        }

        if (readiness.UnreconciledCount > 0)
        {
            return "Há transferências ou pagamentos de fatura sem conciliação confirmada.";
        }

        return null;
    }

    private static decimal Percent(int part, int total) =>
        total <= 0 ? 0 : Math.Round(part / (decimal)total * 100m, 1);
}
