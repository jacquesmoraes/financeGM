using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class InterCheckingCsvParser : IDocumentParser
{
    public string ParserId => "inter-checking-csv";
    public string? InstitutionCode => "INTER";
    public FinancialDocumentType DocumentType => FinancialDocumentType.BankStatement;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Csv;
    public string LayoutVersion => "inter-checking-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Csv || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        return sampleText.Contains("Extrato Conta Corrente", StringComparison.OrdinalIgnoreCase)
            && sampleText.Contains("Data Lançamento", StringComparison.OrdinalIgnoreCase)
            ? 0.96m
            : 0m;
    }

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        using var memory = new MemoryStream();
        await request.Content.CopyToAsync(memory, cancellationToken);
        var sample = DocumentTextDecoder.Decode(memory.ToArray());
        var lines = sample.Split('\n');
        var headerIndex = Array.FindIndex(lines, line => line.Contains("Data Lançamento", StringComparison.OrdinalIgnoreCase));
        if (headerIndex < 0)
        {
            return new ParseResult(DocumentType, InstitutionCode, null, [], ["O CSV do extrato Inter não possui a linha de colunas esperada."], false, false, null, null);
        }

        decimal? declaredClosing = null;
        foreach (var line in lines.Take(headerIndex))
        {
            if (line.StartsWith("Saldo", StringComparison.OrdinalIgnoreCase)
                && BrazilianMoneyParser.TryParse(line.Split(';').Last(), out var saldo))
            {
                declaredClosing = saldo;
            }
        }

        var body = string.Join('\n', lines.Skip(headerIndex));
        using var reader = new StringReader(body);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = ";",
            HasHeaderRecord = true,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null,
            TrimOptions = TrimOptions.Trim
        });

        await csv.ReadAsync();
        csv.ReadHeader();
        var records = new List<ParsedTransaction>();
        var rejected = new List<RejectedParseLine>();
        decimal? opening = null;
        decimal? closing = declaredClosing;
        DateOnly? closingDate = null;
        var lineNumber = headerIndex + 1;

        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;
            var dateRaw = csv.GetField("Data Lançamento");
            var description = csv.GetField("Descrição");
            var amountRaw = csv.GetField("Valor");
            var balanceRaw = csv.GetField("Saldo");
            if (string.IsNullOrWhiteSpace(dateRaw) && string.IsNullOrWhiteSpace(description) && string.IsNullOrWhiteSpace(amountRaw))
            {
                continue;
            }

            var content = string.Join(" | ", new[] { dateRaw, description, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!BrazilianDateParser.TryParse(dateRaw, out var date))
            {
                rejected.Add(new RejectedParseLine(lineNumber, content, "Data inválida."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                rejected.Add(new RejectedParseLine(lineNumber, content, "Descrição vazia."));
                continue;
            }

            if (!BrazilianMoneyParser.TryParse(amountRaw, out var amount))
            {
                rejected.Add(new RejectedParseLine(lineNumber, content, "Valor inválido."));
                continue;
            }

            if (BrazilianMoneyParser.TryParse(balanceRaw, out var balance))
            {
                opening ??= balance - amount;
                closing = balance;
                closingDate = date;
            }

            records.Add(new ParsedTransaction(null, date, date, description.Trim(), amount, "BRL", TransactionKind.Other, null, null, null));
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
            opening is null && closing is null ? null : new DeclaredBalances(opening, closing, closingDate, null));
    }
}
