using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using FamilyFinance.Infrastructure.Reporting;

namespace FamilyFinance.UnitTests;

public sealed class QuestPdfReportRendererTests
{
    [Fact]
    public void Renderer_creates_a_pdf_without_inventing_unavailable_modules()
    {
        var report = new FinancialReportDto(
            "Monthly",
            "Competência 2026-01",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31),
            "Competence",
            "CompetenceMonth",
            true,
            false,
            ["Totais confirmados."],
            1000m,
            10.50m,
            989.50m,
            1000m,
            10.50m,
            989.50m,
            0m,
            0m,
            0m,
            0m,
            0m,
            0m,
            new PeriodComparisonDto(
                new DateOnly(2025, 12, 1),
                new DateOnly(2025, 12, 31),
                0m,
                0m,
                0m,
                null,
                null,
                false,
                false,
                "O período anterior não tem documentos suficientes."),
            [new MonthlyPointDto(2026, 1, 1000m, 10.50m)],
            [new CategorySliceDto(null, "Pendente", 10.50m, 100m)],
            null,
            "Open",
            [],
            [
                new ReportTraceLineDto(
                    Guid.NewGuid(),
                    new DateOnly(2026, 1, 15),
                    "2026-01",
                    "Padaria",
                    10.50m,
                    CashDirection.Outflow,
                    "BRL",
                    TransactionKind.Expense,
                    null,
                    null,
                    Guid.NewGuid(),
                    "Conta conjunta BB",
                    null,
                    null,
                    Guid.NewGuid(),
                    "extrato.csv",
                    Guid.NewGuid(),
                    Guid.NewGuid())
            ],
            new BudgetReportSectionDto(false, "Ainda não há orçamento gravado para este período.", null, 10.50m, null, null, null, 0m, null, 0m),
            new InvestmentReportSectionDto(false, "Ainda não há posição de investimentos confirmada.", null, null, null, 0m, 0m, null, null),
            new NetWorthReportSectionDto(false, "Ainda não há patrimônio líquido para este período.", null, null, null, null, null),
            new GoalsReportSectionDto(false, "Ainda não há meta cadastrada para este período.", 0, 0, []));

        var pdf = new QuestPdfReportRenderer().Render(report);
        Assert.True(pdf.Length > 4);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
