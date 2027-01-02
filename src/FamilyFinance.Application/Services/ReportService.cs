using System.Globalization;
using System.Text;
using System.Text.Json;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class ReportService
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly DashboardService _dashboard;
    private readonly MonthlyCloseService _closes;
    private readonly IReportPdfRenderer _pdf;
    private readonly BudgetService _budget;
    private readonly InvestmentPortfolioService _investments;
    private readonly NetWorthService _netWorth;
    private readonly GoalService _goals;
    private readonly ExpenseLabelService _labels;

    public ReportService(
        IAppDbContext db,
        ICurrentUser currentUser,
        DashboardService dashboard,
        MonthlyCloseService closes,
        IReportPdfRenderer pdf,
        BudgetService budget,
        InvestmentPortfolioService investments,
        NetWorthService netWorth,
        GoalService goals,
        ExpenseLabelService labels)
    {
        _db = db;
        _currentUser = currentUser;
        _dashboard = dashboard;
        _closes = closes;
        _pdf = pdf;
        _budget = budget;
        _investments = investments;
        _netWorth = netWorth;
        _goals = goals;
        _labels = labels;
    }

    public Task<FinancialReportDto> GetMonthlyAsync(int? year, int? month, string? view, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var selectedYear = year ?? today.Year;
        var selectedMonth = month ?? today.Month;
        ValidateYearMonth(selectedYear, selectedMonth);
        return BuildAsync(
            "Monthly",
            new DashboardFilter(selectedYear, selectedMonth, null, null, null, null, null, null, null, view),
            selectedYear,
            selectedMonth,
            cancellationToken);
    }

    public Task<FinancialReportDto> GetAnnualAsync(int? year, string? view, CancellationToken cancellationToken)
    {
        var selectedYear = year ?? DateOnly.FromDateTime(DateTime.Today).Year;
        ValidateYear(selectedYear);
        return BuildAsync(
            "Annual",
            new DashboardFilter(selectedYear, null, null, null, null, null, null, null, null, view),
            selectedYear,
            null,
            cancellationToken);
    }

    public async Task<byte[]> GetMonthlyPdfAsync(int? year, int? month, string? view, CancellationToken cancellationToken)
        => _pdf.Render(await GetMonthlyAsync(year, month, view, cancellationToken));

    public async Task<byte[]> GetAnnualPdfAsync(int? year, string? view, CancellationToken cancellationToken)
        => _pdf.Render(await GetAnnualAsync(year, view, cancellationToken));

    public async Task<(byte[] Content, string ContentType, string FileName)> ExportAsync(
        string? format,
        int? year,
        int? month,
        string? view,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var report = month is null
            ? await GetAnnualAsync(year, view, cancellationToken)
            : await GetMonthlyAsync(year, month, view, cancellationToken);
        var export = new MovementExportDto(report.From, report.To, report.View, report.Lines);
        var stamp = month is null ? $"{report.From:yyyy}" : $"{report.From:yyyy-MM}";
        var normalized = (format ?? "csv").Trim().ToLowerInvariant();

        if (normalized is "json")
        {
            return (JsonSerializer.SerializeToUtf8Bytes(export, JsonOptions), "application/json", $"movimentacoes-{stamp}.json");
        }

        if (normalized is not "csv")
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["format"] = ["Use csv ou json."]
            });
        }

        return (Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ToCsv(report.Lines))).ToArray(), "text/csv", $"movimentacoes-{stamp}.csv");
    }

    private async Task<FinancialReportDto> BuildAsync(
        string kind,
        DashboardFilter filter,
        int year,
        int? month,
        CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        var dashboard = await _dashboard.GetAsync(filter, cancellationToken);
        var monthlyPoints = dashboard.Monthly.Where(x => x.Year == year).ToList();
        var lines = await LoadLinesAsync(dashboard, cancellationToken);
        DataQualityDto? quality = null;
        string? closeStatus = null;
        var months = new List<AnnualMonthStatusDto>();
        var notes = dashboard.IndicatorNotes.ToList();

        if (month is int selectedMonth)
        {
            var close = await _closes.GetAsync($"{year:D4}-{selectedMonth:D2}", cancellationToken);
            quality = close.Quality;
            closeStatus = close.Status.ToString();
            notes.AddRange(close.Notes);
            if (close.Status != MonthlyCloseStatus.Closed)
            {
                notes.Add("O mês ainda não está fechado. O relatório usa os lançamentos confirmados até agora.");
            }
        }
        else
        {
            for (var current = 1; current <= 12; current++)
            {
                var competence = $"{year:D4}-{current:D2}";
                var close = await _closes.GetAsync(competence, cancellationToken);
                var point = monthlyPoints.FirstOrDefault(x => x.Month == current);
                months.Add(new AnnualMonthStatusDto(
                    competence,
                    close.Status.ToString(),
                    point?.Income ?? 0m,
                    point?.Expenses ?? 0m,
                    close.Quality.DocumentCoveragePercent,
                    close.Quality.PendingReviewCount));
            }

            notes.Add("O fechamento continua mensal. O relatório anual só consolida os meses do ano escolhido.");
            var blocking = months
                .Where(x => x.Status != MonthlyCloseStatus.Closed.ToString() || x.DocumentCoveragePercent < 100m)
                .Select(x => x.CompetenceMonth)
                .ToList();
            if (blocking.Count > 0)
            {
                notes.Add($"Meses que impedem conclusão: {string.Join(", ", blocking)}.");
            }
        }

        var indicatorsPartial = dashboard.IndicatorsPartial
            || (quality?.PendingReviewCount ?? 0) > 0
            || (month is null && months.Any(x => x.Status != MonthlyCloseStatus.Closed.ToString() || x.DocumentCoveragePercent < 100m));

        var budget = await _budget.GetReportSectionAsync(year, month, cancellationToken);
        notes.Add(budget.Available
            ? "O orçamento do relatório usa os limites gravados e as despesas confirmadas da competência."
            : budget.Note);
        var investments = await _investments.GetReportSectionAsync(year, month, cancellationToken);
        notes.Add(investments.Available
            ? "A evolução da carteira usa a última posição confirmada e não trata variação patrimonial como rentabilidade sem aportes e resgates."
            : investments.Note);
        var netWorth = await _netWorth.GetReportSectionAsync(year, month, cancellationToken);
        notes.Add(netWorth.Available
            ? "O patrimônio líquido do relatório usa o fim do período e soma bens e investimentos por referência. Conta corrente e poupança não entram no total."
            : netWorth.Note);
        var goals = await _goals.GetReportSectionAsync(year, month, cancellationToken);
        notes.Add(goals.Available
            ? "As metas do relatório usam o progresso automático quando há dados suficientes e o acompanhamento manual nos demais casos."
            : goals.Note);

        return new FinancialReportDto(
            kind,
            dashboard.PeriodLabel,
            dashboard.From,
            dashboard.To,
            dashboard.View,
            dashboard.DateBasis,
            dashboard.HasTransactions,
            indicatorsPartial,
            notes.Distinct().ToList(),
            dashboard.Income,
            dashboard.Expenses,
            dashboard.Result,
            dashboard.CashInflow,
            dashboard.CashOutflow,
            dashboard.CashMovement,
            dashboard.Contributions,
            dashboard.GrossContributions,
            dashboard.ExternalRedemptions,
            dashboard.CardExpenses,
            dashboard.InvoiceTotal,
            dashboard.FutureCommitment,
            dashboard.Previous,
            monthlyPoints,
            dashboard.ExpensesByCategory,
            quality,
            closeStatus,
            months,
            lines,
            budget,
            investments,
            netWorth,
            goals);
    }

    private async Task<IReadOnlyList<ReportTraceLineDto>> LoadLinesAsync(DashboardDto dashboard, CancellationToken cancellationToken)
    {
        var query = _db.Transactions.Where(x => !x.IsReversed);
        if (dashboard.DateBasis == "CompetenceMonth")
        {
            var from = $"{dashboard.From:yyyy-MM}";
            var to = $"{dashboard.To:yyyy-MM}";
            query = query.Where(x => x.CompetenceMonth.CompareTo(from) >= 0 && x.CompetenceMonth.CompareTo(to) <= 0);
        }
        else
        {
            query = query.Where(x => x.TransactionDate >= dashboard.From && x.TransactionDate <= dashboard.To);
        }

        var transactions = await query
            .OrderBy(x => x.TransactionDate)
            .ThenBy(x => x.OriginalDescription)
            .ToListAsync(cancellationToken);

        var accountIds = transactions.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();
        var cardIds = transactions.Where(x => x.CreditCardId.HasValue).Select(x => x.CreditCardId!.Value).Distinct().ToList();
        var categoryIds = transactions.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var documentIds = transactions.Where(x => x.ImportedDocumentId.HasValue).Select(x => x.ImportedDocumentId!.Value).Distinct().ToList();
        var accounts = await _db.Accounts.Where(x => accountIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var cards = await _db.CreditCards.Where(x => cardIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var categories = await _db.Categories.Where(x => categoryIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var documents = await _db.ImportedDocuments.Where(x => documentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.OriginalFileName, cancellationToken);
        var labelsByTransaction = await _labels.MapByTransactionIdsAsync(
            transactions.Select(x => x.Id).ToList(),
            cancellationToken);

        return transactions.Select(item => new ReportTraceLineDto(
            item.Id,
            item.TransactionDate,
            item.CompetenceMonth,
            item.OriginalDescription,
            item.Amount,
            item.Direction,
            item.Currency,
            item.Kind,
            item.CategoryId,
            item.CategoryId is Guid categoryId && categories.TryGetValue(categoryId, out var categoryName) ? categoryName : null,
            item.AccountId,
            item.AccountId is Guid accountId && accounts.TryGetValue(accountId, out var accountName) ? accountName : null,
            item.CreditCardId,
            item.CreditCardId is Guid cardId && cards.TryGetValue(cardId, out var cardName) ? cardName : null,
            item.ImportedDocumentId,
            item.ImportedDocumentId is Guid documentId && documents.TryGetValue(documentId, out var fileName) ? fileName : null,
            item.ImportRecordId,
            item.ImportBatchId,
            ExpenseLabelService.LabelsFor(labelsByTransaction, item.Id))).ToList();
    }

    private static string ToCsv(IReadOnlyList<ReportTraceLineDto> lines)
    {
        var builder = new StringBuilder();
        builder.AppendLine("data;competencia;descricao;valor;direcao;moeda;natureza;categoria;conta;cartao;documento;lancamento;registro;lote");
        foreach (var line in lines)
        {
            builder.Append(line.TransactionDate.ToString("dd/MM/yyyy", Brazil)).Append(';')
                .Append(Escape(line.CompetenceMonth)).Append(';')
                .Append(Escape(line.OriginalDescription)).Append(';')
                .Append(line.Amount.ToString("0.00", Brazil)).Append(';')
                .Append(line.Direction).Append(';')
                .Append(Escape(line.Currency)).Append(';')
                .Append(line.Kind).Append(';')
                .Append(Escape(line.CategoryName)).Append(';')
                .Append(Escape(line.AccountName)).Append(';')
                .Append(Escape(line.CreditCardName)).Append(';')
                .Append(Escape(line.OriginalFileName)).Append(';')
                .Append(line.TransactionId).Append(';')
                .Append(line.ImportRecordId).Append(';')
                .Append(line.ImportBatchId)
                .AppendLine();
        }

        return builder.ToString();
    }

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Contains(';') || text.Contains('"') || text.Contains('\n'))
        {
            return $"\"{text.Replace("\"", "\"\"")}\"";
        }

        return text;
    }

    private static UnavailableSectionDto Unavailable(string note) => new(false, note);

    private static void ValidateYearMonth(int year, int month)
    {
        ValidateYear(year);
        if (month is < 1 or > 12)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["month"] = ["Informe um mês entre 1 e 12."]
            });
        }
    }

    private static void ValidateYear(int year)
    {
        if (year is < 2000 or > 2100)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["year"] = ["Informe um ano válido."]
            });
        }
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
