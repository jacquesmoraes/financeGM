using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class XpMovementsCsvParser : IDocumentParser
{
    public string ParserId => "xp-movements-csv";
    public string? InstitutionCode => "XP";
    public FinancialDocumentType DocumentType => FinancialDocumentType.InvestmentMovements;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Csv;
    public string LayoutVersion => "xp-movements-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Csv || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        var header = sampleText.Split('\n', 2)[0];
        return header.Contains("Data", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Hora", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Descricao", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Valor", StringComparison.OrdinalIgnoreCase)
            && header.Contains("Saldo", StringComparison.OrdinalIgnoreCase)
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
            Delimiter = ";",
            HasHeaderRecord = true,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null,
            TrimOptions = TrimOptions.Trim
        });

        if (!await csv.ReadAsync() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            return new ParseResult(DocumentType, InstitutionCode, null, [], ["O CSV da XP não possui cabeçalho legível."], false, false, null, null);
        }

        var records = new List<ParsedTransaction>();
        var rejected = new List<RejectedParseLine>();
        var balances = new List<(DateOnly Date, decimal Amount, decimal Balance)>();
        var line = 1;
        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            line++;
            var dateRaw = csv.GetField("Data");
            var description = csv.GetField("Descricao");
            var amountRaw = csv.GetField("Valor");
            var balanceRaw = csv.GetField("Saldo");
            if (string.IsNullOrWhiteSpace(dateRaw) && string.IsNullOrWhiteSpace(description) && string.IsNullOrWhiteSpace(amountRaw))
            {
                continue;
            }

            var content = string.Join(" | ", new[] { dateRaw, description, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!BrazilianDateParser.TryParse(dateRaw, out var date))
            {
                rejected.Add(new RejectedParseLine(line, content, "Data inválida."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                rejected.Add(new RejectedParseLine(line, content, "Descrição vazia."));
                continue;
            }

            if (!BrazilianMoneyParser.TryParse(amountRaw, out var amount))
            {
                rejected.Add(new RejectedParseLine(line, content, "Valor inválido."));
                continue;
            }

            records.Add(new ParsedTransaction(null, date, date, description.Trim(), amount, "BRL", TransactionKind.Other, null, null, null));
            if (BrazilianMoneyParser.TryParse(balanceRaw, out var balance))
            {
                balances.Add((date, amount, balance));
            }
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
            BuildBalances(balances));
    }

    private static DeclaredBalances? BuildBalances(IReadOnlyList<(DateOnly Date, decimal Amount, decimal Balance)> balances)
    {
        if (balances.Count == 0)
        {
            return null;
        }

        var newestFirst = balances[0].Date >= balances[^1].Date;
        var newest = newestFirst ? balances[0] : balances[^1];
        var oldest = newestFirst ? balances[^1] : balances[0];
        return new DeclaredBalances(oldest.Balance - oldest.Amount, newest.Balance, newest.Date, null);
    }
}
