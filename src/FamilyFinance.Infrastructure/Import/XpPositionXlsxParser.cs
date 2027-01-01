using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class XpPositionXlsxParser : IDocumentParser
{
    private static readonly HashSet<string> KnownSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "Fundos de Investimentos",
        "Ações"
    };

    private static readonly Regex HistoricalPositionDate = new(
        @"Data da Posi[cç][aã]o Hist[oó]rica\s*:\s*(\d{1,2}/\d{1,2}/\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public string ParserId => "xp-position-xlsx";
    public string? InstitutionCode => "XP";
    public FinancialDocumentType DocumentType => FinancialDocumentType.InvestmentPosition;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Xlsx;
    public string LayoutVersion => "xp-position-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Xlsx || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        var hasSheet = sampleText.Contains("Sua carteira", StringComparison.OrdinalIgnoreCase);
        var hasTotal = sampleText.Contains("Total investido", StringComparison.OrdinalIgnoreCase);
        var hasSection = sampleText.Contains("Fundos de Investimentos", StringComparison.OrdinalIgnoreCase)
            || sampleText.Contains("Ações", StringComparison.OrdinalIgnoreCase);
        return hasTotal && (hasSheet || hasSection) ? 0.97m : 0m;
    }

    public Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        using var workbook = new XLWorkbook(request.Content);
        var sheet = workbook.Worksheets.FirstOrDefault(x => x.Name.Equals("Sua carteira", StringComparison.OrdinalIgnoreCase))
            ?? workbook.Worksheets.First();
        var used = sheet.RangeUsed();
        if (used is null)
        {
            return Task.FromResult(Empty(["A planilha de posição da XP está vazia."]));
        }

        var lastRow = used.LastRow().RowNumber();
        var lastCol = Math.Max(used.LastColumn().ColumnNumber(), 7);
        var reportDate = ReadReportDate(sheet);
        var warnings = new List<string>();
        if (reportDate is null)
        {
            warnings.Add("A data da posição da XP não foi encontrada no cabeçalho.");
        }

        var totals = ReadTotals(sheet, lastCol);
        var records = new List<ParsedTransaction>();
        var rejected = new List<RejectedParseLine>();
        string? section = null;
        string? assetClass = null;
        Dictionary<string, int>? columns = null;

        for (var row = 1; row <= lastRow; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = Text(sheet.Cell(row, 1));
            if (IsSectionTitle(sheet, row, lastCol, first))
            {
                if (!KnownSections.Contains(first))
                {
                    warnings.Add($"A seção '{first}' ainda não possui layout observado e foi ignorada.");
                    section = null;
                    columns = null;
                    continue;
                }

                section = first;
                assetClass = first;
                columns = null;
                continue;
            }

            if (section is null)
            {
                continue;
            }

            if (TryReadHeader(sheet, row, lastCol, out var header))
            {
                columns = header;
                if (LooksLikeAllocationLabel(first))
                {
                    assetClass = AllocationClass(first) ?? assetClass;
                }

                continue;
            }

            if (LooksLikeAllocationLabel(first))
            {
                assetClass = AllocationClass(first) ?? assetClass;
                continue;
            }

            if (columns is null || string.IsNullOrWhiteSpace(first))
            {
                continue;
            }

            var amountColumn = columns.TryGetValue("Saldo", out var balance) ? balance
                : columns.TryGetValue("Saldo líquido", out var net) ? net
                : 0;
            var amountRaw = amountColumn == 0 ? string.Empty : Text(sheet.Cell(row, amountColumn));
            var content = string.Join(" | ", new[] { first, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (reportDate is null)
            {
                rejected.Add(new RejectedParseLine(row, content, "Data da posição ausente."));
                continue;
            }

            if (!BrazilianMoneyParser.TryParse(amountRaw, out var amount))
            {
                rejected.Add(new RejectedParseLine(row, content, "Saldo da posição inválido."));
                continue;
            }

            records.Add(new ParsedTransaction(
                first,
                reportDate.Value,
                reportDate,
                $"{section}: {first}",
                amount,
                "BRL",
                TransactionKind.Investment,
                null,
                null,
                null,
                "POSITION",
                assetClass,
                ReadOptionalNumber(sheet, row, columns, "Qtd. total"),
                ReadOptionalMoney(sheet, row, columns, "Valor aplicado"),
                ReadOptionalMoney(sheet, row, columns, "Saldo líquido"),
                ReadOptionalPercent(sheet, row, columns, "% Alocação")));
        }

        if (records.Count == 0 && rejected.Count == 0)
        {
            warnings.Add("Nenhum ativo da posição da XP foi reconhecido neste arquivo.");
        }

        var preview = $"Posição XP em {(reportDate?.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR")) ?? "data não lida")}. {records.Count} ativo(s) reconhecido(s).";
        return Task.FromResult(new ParseResult(
            DocumentType,
            InstitutionCode,
            null,
            records,
            warnings,
            false,
            false,
            null,
            preview,
            rejected,
            totals is null
                ? null
                : new DeclaredBalances(0m, totals.Value.TotalInvested, reportDate, totals.Value.Available)));
    }

    private static ParseResult Empty(IReadOnlyList<string> warnings) =>
        new(FinancialDocumentType.InvestmentPosition, "XP", null, [], warnings, false, false, null, null);

    private static DateOnly? ReadReportDate(IXLWorksheet sheet)
    {
        foreach (var header in HeaderTexts(sheet))
        {
            var historical = HistoricalPositionDate.Match(header);
            if (historical.Success && BrazilianDateParser.TryParse(historical.Groups[1].Value, out var historicalDate))
            {
                return historicalDate;
            }
        }

        foreach (var header in HeaderTexts(sheet))
        {
            var parts = header.Split('|', 2, StringSplitOptions.TrimEntries);
            var candidate = parts.Length == 2 ? parts[1] : header;
            var datePart = candidate.Split(',', 2)[0].Trim();
            if (BrazilianDateParser.TryParse(datePart, out var date))
            {
                return date;
            }
        }

        return null;
    }

    private static IEnumerable<string> HeaderTexts(IXLWorksheet sheet)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in new[] { 6, 1 })
        {
            var text = Text(sheet.Cell(1, column));
            if (!string.IsNullOrWhiteSpace(text) && seen.Add(text))
            {
                yield return text;
            }
        }

        var lastCol = sheet.RangeUsed()?.LastColumn().ColumnNumber() ?? 7;
        for (var column = 1; column <= lastCol; column++)
        {
            var text = Text(sheet.Cell(1, column));
            if (!string.IsNullOrWhiteSpace(text) && seen.Add(text))
            {
                yield return text;
            }
        }
    }

    private static (decimal? TotalInvested, decimal? Available)? ReadTotals(IXLWorksheet sheet, int lastCol)
    {
        for (var row = 1; row <= 8; row++)
        {
            var totalCol = FindHeaderColumn(sheet, row, lastCol, "Total investido");
            if (totalCol is null)
            {
                continue;
            }

            var availableCol = FindHeaderColumn(sheet, row, lastCol, "Saldo Disponível");
            var values = sheet.Row(row + 1);
            decimal? total = BrazilianMoneyParser.TryParse(Text(values.Cell(totalCol.Value)), out var invested) ? invested : null;
            decimal? available = availableCol is int col && BrazilianMoneyParser.TryParse(Text(values.Cell(col)), out var cash) ? cash : null;
            return (total, available);
        }

        return null;
    }

    private static bool IsSectionTitle(IXLWorksheet sheet, int row, int lastCol, string first)
    {
        if (string.IsNullOrWhiteSpace(first) || LooksLikeAllocationLabel(first))
        {
            return false;
        }

        if (KnownSections.Contains(first))
        {
            return true;
        }

        var othersEmpty = true;
        for (var col = 2; col <= Math.Min(lastCol, 6); col++)
        {
            if (!string.IsNullOrWhiteSpace(Text(sheet.Cell(row, col))))
            {
                othersEmpty = false;
                break;
            }
        }

        return othersEmpty && first.Length <= 40 && !BrazilianMoneyParser.TryParse(first, out _) && sheet.Cell(row, 1).IsMerged();
    }

    private static bool TryReadHeader(IXLWorksheet sheet, int row, int lastCol, out Dictionary<string, int> columns)
    {
        columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var col = 1; col <= lastCol; col++)
        {
            var text = Text(sheet.Cell(row, col));
            if (!string.IsNullOrWhiteSpace(text))
            {
                columns[text] = col;
            }
        }

        return columns.ContainsKey("Saldo") && columns.ContainsKey("% Alocação");
    }

    private static int? FindHeaderColumn(IXLWorksheet sheet, int row, int lastCol, string header)
    {
        for (var col = 1; col <= lastCol; col++)
        {
            if (HeaderMatches(Text(sheet.Cell(row, col)), header))
            {
                return col;
            }
        }

        return null;
    }

    private static bool HeaderMatches(string text, string header) =>
        text.Equals(header, StringComparison.OrdinalIgnoreCase)
        || text.Equals($"{header} histórico", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeAllocationLabel(string value) =>
        value.Contains('%') && value.Contains('|');

    private static string? AllocationClass(string value)
    {
        var parts = value.Split('|', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : null;
    }

    private static decimal? ReadOptionalMoney(IXLWorksheet sheet, int row, IReadOnlyDictionary<string, int> columns, string header) =>
        columns.TryGetValue(header, out var column) && BrazilianMoneyParser.TryParse(Text(sheet.Cell(row, column)), out var amount)
            ? amount
            : null;

    private static decimal? ReadOptionalPercent(IXLWorksheet sheet, int row, IReadOnlyDictionary<string, int> columns, string header)
    {
        if (!columns.TryGetValue(header, out var column))
        {
            return null;
        }

        var raw = Text(sheet.Cell(row, column)).Replace("%", string.Empty, StringComparison.Ordinal);
        return BrazilianMoneyParser.TryParse(raw, out var amount) ? amount : null;
    }

    private static decimal? ReadOptionalNumber(IXLWorksheet sheet, int row, IReadOnlyDictionary<string, int> columns, string header)
    {
        if (!columns.TryGetValue(header, out var column))
        {
            return null;
        }

        var raw = Text(sheet.Cell(row, column));
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var normalized = raw.Trim().Replace(" ", string.Empty).Replace("\u00a0", string.Empty);
        if (normalized.Contains(',') && normalized.Contains('.'))
        {
            normalized = normalized.LastIndexOf(',') > normalized.LastIndexOf('.')
                ? normalized.Replace(".", string.Empty).Replace(',', '.')
                : normalized.Replace(",", string.Empty);
        }
        else if (normalized.Contains(','))
        {
            normalized = normalized.Replace(',', '.');
        }

        return decimal.TryParse(normalized, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var quantity)
            ? quantity
            : null;
    }

    private static string Text(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return string.Empty;
        }

        var formatted = cell.GetFormattedString();
        return string.IsNullOrWhiteSpace(formatted) ? cell.GetString().Trim() : formatted.Trim();
    }
}
