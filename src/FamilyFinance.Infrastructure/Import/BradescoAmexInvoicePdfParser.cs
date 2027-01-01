using System.Globalization;
using System.Text.RegularExpressions;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using UglyToad.PdfPig;

namespace FamilyFinance.Infrastructure.Import;

public sealed partial class BradescoAmexInvoicePdfParser : IDocumentParser
{
    private const double EntryColumnMaxX = 358;
    private readonly IPdfTextExtractor _extractor;

    public BradescoAmexInvoicePdfParser(IPdfTextExtractor extractor)
    {
        _extractor = extractor;
    }

    public string ParserId => "bradesco-amex-pdf";
    public string? InstitutionCode => "BRADESCO";
    public FinancialDocumentType DocumentType => FinancialDocumentType.CreditCardInvoice;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Pdf;
    public string LayoutVersion => "bradesco-amex-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Pdf)
        {
            return 0m;
        }

        var haystack = $"{fileName} {sampleText}";
        var bradesco = haystack.Contains("BRADESCO", StringComparison.OrdinalIgnoreCase);
        var amex = haystack.Contains("AMEX", StringComparison.OrdinalIgnoreCase)
            || haystack.Contains("AMERICAN EXPRESS", StringComparison.OrdinalIgnoreCase);
        return bradesco && amex ? 0.97m : 0m;
    }

    public Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        var extraction = _extractor.Extract(request.Content);
        if (extraction.RequiresOcr)
        {
            return Task.FromResult(new ParseResult(
                FinancialDocumentType.CreditCardInvoice,
                InstitutionCode,
                null,
                [],
                ["O PDF parece conter apenas imagens. É necessário OCR antes de extrair lançamentos."],
                true,
                false,
                null,
                null));
        }

        request.Content.Position = 0;
        var lines = ReadEntryColumnLines(request.Content);
        var textLines = lines.Select(x => x.Text).ToList();
        var referenceDate = FindReferenceDate(textLines);
        var records = new List<ParsedTransaction>();
        var rejected = new List<RejectedParseLine>();
        var warnings = new List<string>();
        var inEntries = false;
        var lineNumber = 0;

        if (referenceDate is null)
        {
            warnings.Add("A data de vencimento ou referência da fatura não foi encontrada. Os lançamentos ficam pendentes até a data ser identificada.");
        }

        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;
            var normalized = DescriptionNormalizer.Normalize(line.Text);
            if (normalized.Contains("LANCAMENTOS", StringComparison.Ordinal)
                || normalized.Contains("HISTORICO DE LANCAMENTOS", StringComparison.Ordinal))
            {
                inEntries = true;
                continue;
            }

            if (!inEntries)
            {
                continue;
            }

            if (normalized.Contains("TOTAL DA FATURA", StringComparison.Ordinal)
                || normalized.Contains("TOTAL PARA", StringComparison.Ordinal))
            {
                break;
            }

            if (line.Text.Contains('%') || string.IsNullOrWhiteSpace(line.Text))
            {
                continue;
            }

            if (referenceDate is null)
            {
                if (LooksLikeEntry(line.Text))
                {
                    rejected.Add(new RejectedParseLine(lineNumber, line.Text, "Data de referência da fatura ausente.", line.Page));
                }

                continue;
            }

            if (!TryParseEntry(line.Text, referenceDate.Value, line.Page, out var parsed, out var reason))
            {
                if (LooksLikeEntry(line.Text))
                {
                    rejected.Add(new RejectedParseLine(lineNumber, line.Text, reason, line.Page));
                }

                continue;
            }

            records.Add(parsed);
        }

        var preview = extraction.Text.Length > 1500 ? extraction.Text[..1500] : extraction.Text;
        if (records.Count == 0)
        {
            warnings.Add("Nenhum lançamento da fatura Amex foi reconhecido neste PDF.");
        }

        if (rejected.Count > 0)
        {
            warnings.Add("Há linhas da fatura que não foram interpretadas e precisam de revisão.");
        }

        var total = FindInvoiceTotal(textLines);
        var previousBalance = FindSummaryAmount(extraction.Text, "SALDO ANTERIOR");
        var credits = FindSummaryAmount(extraction.Text, "CREDITOS PAGAMENTOS")
            ?? FindSummaryAmount(extraction.Text, "CREDITOS/PAGAMENTOS");
        var charges = FindSummaryAmount(extraction.Text, "COMPRAS DEBITOS")
            ?? FindSummaryAmount(extraction.Text, "COMPRAS/DEBITOS");
        if (previousBalance is decimal previous
            && credits is decimal paid
            && charges is decimal current
            && total is decimal declared
            && decimal.Round(previous - paid + current, 2, MidpointRounding.AwayFromZero) != decimal.Round(declared, 2, MidpointRounding.AwayFromZero))
        {
            warnings.Add("O resumo da fatura não fecha com o total declarado.");
        }

        return Task.FromResult(new ParseResult(
            FinancialDocumentType.CreditCardInvoice,
            InstitutionCode,
            null,
            records,
            warnings,
            false,
            false,
            null,
            preview,
            rejected,
            total is null ? null : new DeclaredBalances(previousBalance, total, referenceDate, null)));
    }

    private static IReadOnlyList<PdfLine> ReadEntryColumnLines(Stream content)
    {
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        using var document = PdfDocument.Open(content);
        var lines = new List<PdfLine>();
        foreach (var page in document.GetPages())
        {
            var pageLines = page.GetWords()
                .Where(word => word.BoundingBox.Left < EntryColumnMaxX)
                .GroupBy(word => Math.Round(word.BoundingBox.Bottom, 0))
                .OrderByDescending(group => group.Key)
                .Select(group => string.Join(" ", group.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text)))
                .ToList();
            lines.AddRange(AttachWrappedCreditMarks(page.Number, pageLines));
        }

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        return lines;
    }

    private static IEnumerable<PdfLine> AttachWrappedCreditMarks(int page, IReadOnlyList<string> pageLines)
    {
        var merged = new List<string>(pageLines.Count);
        foreach (var text in pageLines)
        {
            if (IsCreditMark(text)
                && merged.Count > 0
                && CanReceiveCreditMark(merged[^1]))
            {
                merged[^1] = $"{merged[^1].TrimEnd()} -";
                continue;
            }

            merged.Add(text);
        }

        return merged.Select(text => new PdfLine(page, text));
    }

    private static bool IsCreditMark(string text) =>
        text.Trim() is "-" or "–" or "—";

    private static bool CanReceiveCreditMark(string line) =>
        EntryRegex().IsMatch(line)
        && AmountRegex().IsMatch(line)
        && !line.TrimEnd().EndsWith('-')
        && !line.TrimEnd().EndsWith('–')
        && !line.TrimEnd().EndsWith('—');

    private static bool LooksLikeEntry(string line) =>
        EntryRegex().IsMatch(line) || AmountRegex().IsMatch(line);

    private static bool TryParseEntry(string line, DateOnly referenceDate, int page, out ParsedTransaction parsed, out string reason)
    {
        parsed = null!;
        reason = "Linha de lançamento não reconhecida.";
        var match = EntryRegex().Match(line);
        if (!match.Success)
        {
            return false;
        }

        if (!TryParseDayMonth(match.Groups["date"].Value, referenceDate, out var date))
        {
            reason = "Data do lançamento inválida.";
            return false;
        }

        var amounts = AmountRegex().Matches(line)
            .Select(item => BrazilianMoneyParser.TryParse(item.Value, out var amount) ? amount : (decimal?)null)
            .Where(amount => amount.HasValue)
            .Select(amount => amount!.Value)
            .ToList();
        if (amounts.Count == 0)
        {
            reason = "Valor do lançamento ausente.";
            return false;
        }

        var amount = amounts[^1];
        var credit = line.TrimEnd().EndsWith('-') || amount < 0;
        var signed = credit ? Math.Abs(amount) : -Math.Abs(amount);
        var description = CleanDescription(match.Groups["body"].Value);
        if (string.IsNullOrWhiteSpace(description))
        {
            reason = "Descrição vazia.";
            return false;
        }

        parsed = new ParsedTransaction(
            null,
            date,
            date,
            description,
            signed,
            "BRL",
            TransactionKind.Other,
            null,
            null,
            page);
        reason = string.Empty;
        return true;
    }

    private sealed record PdfLine(int Page, string Text);

    private static string CleanDescription(string body)
    {
        var withoutAmounts = AmountRegex().Replace(body, " ");
        withoutAmounts = withoutAmounts
            .Replace("US$", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("R$", " ", StringComparison.OrdinalIgnoreCase)
            .Trim()
            .TrimEnd('-')
            .Trim();
        return DescriptionRegex().Replace(withoutAmounts, " ").Trim();
    }

    private static DateOnly? FindReferenceDate(IReadOnlyList<string> lines)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!lines[index].Contains("VENCIMENTO", StringComparison.OrdinalIgnoreCase)
                && !DescriptionNormalizer.Normalize(lines[index]).Contains("VENCIMENTO", StringComparison.Ordinal))
            {
                continue;
            }

            for (var offset = 0; offset <= 2 && index + offset < lines.Count; offset++)
            {
                var match = FullDateRegex().Match(lines[index + offset]);
                if (match.Success && BrazilianDateParser.TryParse(match.Value, out var dueDate))
                {
                    return dueDate;
                }
            }
        }

        foreach (var line in lines)
        {
            var match = FullDateRegex().Match(line);
            if (match.Success && BrazilianDateParser.TryParse(match.Value, out var date))
            {
                return date;
            }
        }

        return null;
    }

    private static decimal? FindSummaryAmount(string text, string label)
    {
        var normalized = DescriptionNormalizer.Normalize(text.Replace("/", " ", StringComparison.Ordinal));
        var index = normalized.IndexOf(label, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var slice = normalized[index..Math.Min(normalized.Length, index + 80)];
        var match = AmountRegex().Match(slice.Replace("R$", " ", StringComparison.OrdinalIgnoreCase));
        return match.Success && BrazilianMoneyParser.TryParse(match.Value, out var amount) ? amount : null;
    }

    private static decimal? FindInvoiceTotal(IReadOnlyList<string> lines)
    {
        decimal? fallback = null;
        foreach (var line in lines)
        {
            var normalized = DescriptionNormalizer.Normalize(line);
            var amounts = AmountRegex().Matches(line);
            if (amounts.Count == 0 || !BrazilianMoneyParser.TryParse(amounts[^1].Value, out var total))
            {
                continue;
            }

            if (normalized.Contains("TOTAL DA FATURA EM REAL", StringComparison.Ordinal))
            {
                return total;
            }

            if (fallback is null
                && normalized.Contains("TOTAL", StringComparison.Ordinal)
                && normalized.Contains("FATURA", StringComparison.Ordinal))
            {
                fallback = total;
            }
        }

        return fallback;
    }

    private static bool TryParseDayMonth(string raw, DateOnly referenceDate, out DateOnly date)
    {
        date = default;
        if (!DateOnly.TryParseExact(raw, "dd/MM", CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var dayMonth))
        {
            return false;
        }

        var year = referenceDate.Year;
        if (dayMonth.Month > referenceDate.Month)
        {
            year--;
        }

        date = new DateOnly(year, dayMonth.Month, dayMonth.Day);
        return true;
    }

    [GeneratedRegex(@"^(?<date>\d{2}/\d{2})\s+(?<body>.+)$")]
    private static partial Regex EntryRegex();

    [GeneratedRegex(@"-?\d{1,3}(?:\.\d{3})*,\d{2}")]
    private static partial Regex AmountRegex();

    [GeneratedRegex(@"\d{2}/\d{2}/\d{4}")]
    private static partial Regex FullDateRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex DescriptionRegex();
}
