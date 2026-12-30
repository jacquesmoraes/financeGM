using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class InterInvoiceCsvParser : IDocumentParser
{
    public string ParserId => "inter-invoice-csv";
    public string? InstitutionCode => "INTER";
    public FinancialDocumentType DocumentType => FinancialDocumentType.CreditCardInvoice;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Csv;
    public string LayoutVersion => "inter-invoice-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Csv || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        var header = sampleText.Split('\n', 2)[0];
        return header.Contains("Lançamento", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Descricao", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Valor", StringComparison.OrdinalIgnoreCase)
            ? 0.96m
            : 0m;
    }

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        using var memory = new MemoryStream();
        await request.Content.CopyToAsync(memory, cancellationToken);
        var sample = DocumentTextDecoder.Decode(memory.ToArray()).TrimStart('\uFEFF');
        using var reader = new StringReader(sample);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null,
            TrimOptions = TrimOptions.Trim
        });

        if (!await csv.ReadAsync() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            return new ParseResult(DocumentType, InstitutionCode, null, [], ["O CSV da fatura Inter não possui cabeçalho legível."], false, false, null, null);
        }

        var records = new List<ParsedTransaction>();
        var rejected = new List<RejectedParseLine>();
        decimal? total = null;
        var line = 1;
        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            line++;
            var dateRaw = csv.GetField("Data");
            var description = csv.GetField("Lançamento");
            var amountRaw = csv.GetField("Valor");
            var label = csv.GetField("Descricao");
            if (string.IsNullOrWhiteSpace(dateRaw) && string.IsNullOrWhiteSpace(description) && string.IsNullOrWhiteSpace(amountRaw))
            {
                continue;
            }

            if (string.Equals(label?.Trim(), "Total", StringComparison.OrdinalIgnoreCase)
                && BrazilianMoneyParser.TryParse(amountRaw, out var parsedTotal))
            {
                total = Math.Abs(parsedTotal);
                continue;
            }

            var content = string.Join(" | ", new[] { dateRaw, description, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var hasDescription = !string.IsNullOrWhiteSpace(description);
            var hasAmount = !string.IsNullOrWhiteSpace(amountRaw);
            if (!hasDescription && !hasAmount)
            {
                continue;
            }

            if (!hasDescription)
            {
                rejected.Add(new RejectedParseLine(line, content, "Descrição vazia."));
                continue;
            }

            if (!hasAmount || !BrazilianMoneyParser.TryParse(amountRaw, out var amount))
            {
                rejected.Add(new RejectedParseLine(line, content, "Valor inválido."));
                continue;
            }

            if (!BrazilianDateParser.TryParse(dateRaw, out var date))
            {
                rejected.Add(new RejectedParseLine(line, content, "Data inválida."));
                continue;
            }

            records.Add(new ParsedTransaction(
                null,
                date,
                date,
                description.Trim(),
                amount,
                "BRL",
                TransactionKind.Other,
                null,
                null,
                null));
        }

        return new ParseResult(
            DocumentType,
            InstitutionCode,
            null,
            records,
            [],
            false,
            false,
            csv.HeaderRecord,
            null,
            rejected,
            total is null ? null : new DeclaredBalances(null, total, records.LastOrDefault()?.Date, null));
    }
}
