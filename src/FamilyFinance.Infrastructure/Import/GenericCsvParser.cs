using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class GenericCsvParser : IDocumentParser
{
    public string ParserId => "generic-csv";
    public string? InstitutionCode => null;
    public FinancialDocumentType DocumentType => FinancialDocumentType.Unknown;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Csv;
    public string LayoutVersion => "generic-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
        => format == FamilyFinance.Core.Enums.DocumentFormat.Csv ? 0.72m : 0m;

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        using var memory = new MemoryStream();
        await request.Content.CopyToAsync(memory, cancellationToken);
        var sample = DocumentTextDecoder.Decode(memory.ToArray());
        var delimiter = DetectDelimiter(sample);

        using var csvReader = new StringReader(sample);
        using var csv = new CsvReader(csvReader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null,
            TrimOptions = TrimOptions.Trim
        });

        if (!await csv.ReadAsync() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            return Empty(["O CSV não possui cabeçalho legível."], [], true);
        }

        var headers = csv.HeaderRecord.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        var mapping = request.CsvMapping ?? CsvHeaderMatcher.TryMatch(headers);
        if (mapping is null)
        {
            return new ParseResult(
                FinancialDocumentType.Unknown,
                null,
                null,
                [],
                ["Não foi possível reconhecer as colunas. Informe o mapeamento de data, descrição e valor."],
                false,
                true,
                headers,
                null);
        }

        var records = new List<ParsedTransaction>();
        var warnings = new List<string>();
        var rejected = new List<RejectedParseLine>();
        decimal? openingBalance = null;
        decimal? closingBalance = null;
        DateOnly? closingBalanceDate = null;
        DateOnly? openingBalanceDate = null;
        var line = 1;
        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            line++;
            var dateRaw = csv.GetField(mapping.DateColumn);
            var description = csv.GetField(mapping.DescriptionColumn) ?? string.Empty;
            var amountRaw = mapping.AmountColumn is null ? null : csv.GetField(mapping.AmountColumn);
            var content = string.Join(" | ", new[] { dateRaw, description, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (string.IsNullOrWhiteSpace(dateRaw) && string.IsNullOrWhiteSpace(description) && string.IsNullOrWhiteSpace(amountRaw))
            {
                continue;
            }

            if (!BrazilianDateParser.TryParse(dateRaw, out var date))
            {
                rejected.Add(new RejectedParseLine(line, content, "Data inválida."));
                continue;
            }

            if (!TryReadAmount(csv, mapping, out var signedAmount))
            {
                rejected.Add(new RejectedParseLine(line, content, "Valor inválido."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                rejected.Add(new RejectedParseLine(line, content, "Descrição vazia."));
                continue;
            }

            if (IsBalanceLabel(description))
            {
                CaptureBalance(description, date, signedAmount, ref openingBalance, ref closingBalance, ref closingBalanceDate, ref openingBalanceDate);
                continue;
            }

            records.Add(new ParsedTransaction(
                mapping.ExternalIdColumn is null ? null : csv.GetField(mapping.ExternalIdColumn),
                date,
                date,
                description.Trim(),
                signedAmount,
                "BRL",
                TransactionKind.Other,
                null,
                null,
                null));

            if (!string.IsNullOrWhiteSpace(mapping.BalanceColumn)
                && BrazilianMoneyParser.TryParse(csv.GetField(mapping.BalanceColumn), out var runningBalance))
            {
                openingBalance ??= runningBalance - signedAmount;
                closingBalance = runningBalance;
                closingBalanceDate = date;
            }
        }

        return new ParseResult(
            FinancialDocumentType.Unknown,
            null,
            null,
            records,
            warnings,
            false,
            false,
            headers,
            null,
            rejected,
            openingBalance is null && closingBalance is null
                ? null
                : new DeclaredBalances(
                    openingBalance,
                    closingBalance,
                    closingBalanceDate,
                    null,
                    openingBalanceDate is not null && closingBalanceDate is not null ? openingBalanceDate : null,
                    openingBalanceDate is not null && closingBalanceDate is not null ? closingBalanceDate : null));
    }

    private static ParseResult Empty(IReadOnlyList<string> warnings, IReadOnlyList<string> headers, bool needsMapping)
        => new(FinancialDocumentType.Unknown, null, null, [], warnings, false, needsMapping, headers, null);

    private static bool IsBalanceLabel(string description)
    {
        var compact = CompactBalanceLabel(description);
        return compact is "SALDOANTERIOR" or "SALDODODIA" or "SALDO" or "SALDOFINAL" or "SALDOATUAL";
    }

    private static void CaptureBalance(
        string description,
        DateOnly date,
        decimal signedAmount,
        ref decimal? openingBalance,
        ref decimal? closingBalance,
        ref DateOnly? closingBalanceDate,
        ref DateOnly? openingBalanceDate)
    {
        var compact = CompactBalanceLabel(description);
        if (compact is "SALDOANTERIOR")
        {
            openingBalance ??= signedAmount;
            openingBalanceDate ??= date;
            return;
        }

        closingBalance = signedAmount;
        closingBalanceDate = date;
    }

    private static string CompactBalanceLabel(string description) =>
        DescriptionNormalizer.Normalize(description).Replace(" ", string.Empty);

    private static string DetectDelimiter(string sample)
    {
        var firstLine = sample.Split('\n', 2)[0];
        var semicolons = firstLine.Count(x => x == ';');
        var commas = firstLine.Count(x => x == ',');
        return semicolons >= commas ? ";" : ",";
    }

    private static bool TryReadAmount(CsvReader csv, CsvColumnMapping mapping, out decimal signedAmount)
    {
        signedAmount = 0;
        if (!string.IsNullOrWhiteSpace(mapping.AmountColumn)
            && BrazilianMoneyParser.TryParse(csv.GetField(mapping.AmountColumn), out signedAmount))
        {
            return true;
        }

        decimal debit = 0;
        decimal credit = 0;
        var hasDebit = !string.IsNullOrWhiteSpace(mapping.DebitColumn)
            && BrazilianMoneyParser.TryParse(csv.GetField(mapping.DebitColumn), out debit);
        var hasCredit = !string.IsNullOrWhiteSpace(mapping.CreditColumn)
            && BrazilianMoneyParser.TryParse(csv.GetField(mapping.CreditColumn), out credit);

        if (!hasDebit && !hasCredit)
        {
            return false;
        }

        signedAmount = Math.Abs(credit) - Math.Abs(debit);
        return signedAmount != 0 || hasDebit || hasCredit;
    }
}
