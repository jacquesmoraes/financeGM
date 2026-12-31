using System.Globalization;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FamilyFinance.Infrastructure.Reporting;

public sealed class QuestPdfReportRenderer : IReportPdfRenderer
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    static QuestPdfReportRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Render(FinancialReportDto report)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(36);
                page.Size(PageSizes.A4);
                page.DefaultTextStyle(text => text.FontSize(10).FontColor(Colors.Grey.Darken3));
                page.Header().Column(column =>
                {
                    column.Item().Text("Family Finance").FontSize(11).FontColor(Colors.Teal.Darken2);
                    column.Item().Text(report.Kind == "Annual" ? "Relatório anual" : "Relatório mensal").FontSize(20).SemiBold();
                    column.Item().Text($"{report.PeriodLabel} · visão {(report.View == "Cash" ? "caixa" : "competência")}")
                        .FontColor(Colors.Grey.Darken1);
                    if (report.IndicatorsPartial)
                    {
                        column.Item().Text("Indicadores parciais neste período.").FontColor(Colors.Orange.Darken2);
                    }
                });
                page.Content().PaddingTop(16).Column(column =>
                {
                    column.Spacing(12);
                    column.Item().Element(body => Summary(body, report));
                    column.Item().Element(body => Comparison(body, report));
                    column.Item().Element(body => Categories(body, report));
                    if (report.Kind == "Annual")
                    {
                        column.Item().Element(body => Months(body, report));
                    }

                    column.Item().Element(body => Unavailable(body, report));
                    column.Item().Element(body => Notes(body, report));
                    column.Item().Element(body => Lines(body, report));
                });
                page.Footer().AlignRight().Text(text =>
                {
                    text.Span("Página ");
                    text.CurrentPageNumber();
                    text.Span(" de ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    private static void Summary(IContainer container, FinancialReportDto report)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
            });
            Metric(table, "Receitas", report.Income);
            Metric(table, "Despesas", report.Expenses);
            Metric(table, "Resultado", report.Result);
            Metric(table, "Caixa das contas", report.CashMovement);
            Metric(table, "Aportes líquidos", report.Contributions);
            Metric(table, "Comprometimento futuro", report.FutureCommitment);
        });
    }

    private static void Comparison(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Comparação com o período anterior").SemiBold().FontSize(12);
            if (report.Previous.IsComparable)
            {
                column.Item().Text(
                    $"Receitas {Money(report.Previous.Income)} · despesas {Money(report.Previous.Expenses)} · resultado {Money(report.Previous.Result)}");
            }
            else
            {
                column.Item().Text(report.Previous.Note ?? "A comparação fica indisponível sem cobertura nos dois períodos.");
            }
        });
    }

    private static void Categories(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Distribuição das despesas").SemiBold().FontSize(12);
            if (report.ExpensesByCategory.Count == 0)
            {
                column.Item().Text("Não há despesas categorizadas neste período.");
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                });
                table.Header(header =>
                {
                    header.Cell().Text("Categoria").SemiBold();
                    header.Cell().AlignRight().Text("Valor").SemiBold();
                    header.Cell().AlignRight().Text("Participação").SemiBold();
                });
                foreach (var slice in report.ExpensesByCategory)
                {
                    table.Cell().Text(slice.Name);
                    table.Cell().AlignRight().Text(Money(slice.Amount));
                    table.Cell().AlignRight().Text($"{slice.SharePercent.ToString("0.0", Brazil)}%");
                }
            });
        });
    }

    private static void Months(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Meses do ano").SemiBold().FontSize(12);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                });
                table.Header(header =>
                {
                    header.Cell().Text("Mês").SemiBold();
                    header.Cell().Text("Fechamento").SemiBold();
                    header.Cell().AlignRight().Text("Receitas").SemiBold();
                    header.Cell().AlignRight().Text("Despesas").SemiBold();
                    header.Cell().AlignRight().Text("Cobertura").SemiBold();
                });
                foreach (var month in report.Months)
                {
                    table.Cell().Text(month.CompetenceMonth);
                    table.Cell().Text(month.Status == "Closed" ? "Fechado" : "Aberto");
                    table.Cell().AlignRight().Text(Money(month.Income));
                    table.Cell().AlignRight().Text(Money(month.Expenses));
                    table.Cell().AlignRight().Text($"{month.DocumentCoveragePercent.ToString("0.0", Brazil)}%");
                }
            });
        });
    }

    private static void Unavailable(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Orçamento, investimentos, patrimônio e metas").SemiBold().FontSize(12);
            column.Item().Text(report.Budget.Available
                ? $"Orçamento: planejado {(report.Budget.PlannedExpenses is decimal planned ? Money(planned) : "não definido")} · realizado {Money(report.Budget.RealizedExpenses)}"
                  + (report.Budget.RemainingExpenses is decimal remaining ? $" · restante {Money(remaining)}" : string.Empty)
                  + $" · aportes {Money(report.Budget.RealizedContributions)} · {report.Budget.Note}"
                : $"Orçamento: {report.Budget.Note}");
            column.Item().Text(report.Investments.Available
                ? $"Investimentos: mercado {(report.Investments.MarketValue is decimal market ? Money(market) : "não informado")} · aportes líquidos do período {Money(report.Investments.NetContributions)} · aportes líquidos acumulados {Money(report.Investments.AccumulatedNetContributions)}"
                  + (report.Investments.PeriodReturnPercent is decimal ret ? $" · rentabilidade {ret.ToString("0.0", Brazil)}%" : string.Empty)
                  + $" · {report.Investments.Note}"
                : $"Investimentos: {report.Investments.Note}");
            column.Item().Text(report.NetWorth.Available
                ? $"Patrimônio: ativos {(report.NetWorth.TotalAssets is decimal assets ? Money(assets) : "não informado")} · passivos {(report.NetWorth.TotalLiabilities is decimal liabilities ? Money(liabilities) : "não informado")} · líquido {(report.NetWorth.NetWorth is decimal worth ? Money(worth) : "não informado")} · {report.NetWorth.Note}"
                : $"Patrimônio: {report.NetWorth.Note}");
            column.Item().Text(report.Goals.Available
                ? $"Metas: {report.Goals.CompletedCount} de {report.Goals.ActiveCount} concluída(s) · {report.Goals.Note}"
                : $"Metas: {report.Goals.Note}");
        });
    }

    private static void Notes(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Pendências e qualidade").SemiBold().FontSize(12);
            if (report.Quality is { } quality)
            {
                column.Item().Text(
                    $"Categorizado {quality.CategorizedPercent.ToString("0.0", Brazil)}% · cobertura {quality.DocumentCoveragePercent.ToString("0.0", Brazil)}% · revisões pendentes {quality.PendingReviewCount}");
            }

            foreach (var note in report.Notes)
            {
                column.Item().Text($"• {note}");
            }
        });
    }

    private static void Lines(IContainer container, FinancialReportDto report)
    {
        container.Column(column =>
        {
            column.Item().Text("Rastreio dos lançamentos").SemiBold().FontSize(12);
            if (report.Lines.Count == 0)
            {
                column.Item().Text("Não há lançamentos confirmados neste período.");
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(62);
                    columns.RelativeColumn(3);
                    columns.RelativeColumn();
                    columns.RelativeColumn();
                    columns.RelativeColumn(2);
                });
                table.Header(header =>
                {
                    header.Cell().Text("Data").SemiBold();
                    header.Cell().Text("Descrição").SemiBold();
                    header.Cell().AlignRight().Text("Valor").SemiBold();
                    header.Cell().Text("Categoria").SemiBold();
                    header.Cell().Text("Documento").SemiBold();
                });
                foreach (var line in report.Lines)
                {
                    table.Cell().Text(line.TransactionDate.ToString("dd/MM/yyyy", Brazil));
                    table.Cell().Text(line.OriginalDescription);
                    table.Cell().AlignRight().Text(Money(line.Amount));
                    table.Cell().Text(line.CategoryName ?? "Pendente");
                    table.Cell().Text(line.OriginalFileName ?? "—");
                }
            });
        });
    }

    private static void Metric(TableDescriptor table, string label, decimal value)
    {
        table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(column =>
        {
            column.Item().Text(label).FontColor(Colors.Grey.Darken1);
            column.Item().Text(Money(value)).SemiBold().FontSize(12);
        });
    }

    private static string Money(decimal value) => value.ToString("C", Brazil);
}
