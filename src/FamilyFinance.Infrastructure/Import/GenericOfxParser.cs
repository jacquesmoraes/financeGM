using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;
using OfxNet;

namespace FamilyFinance.Infrastructure.Import;

public sealed partial class GenericOfxParser : IDocumentParser
{
    public string ParserId => "generic-ofx";
    public string? InstitutionCode => null;
    public FinancialDocumentType DocumentType => FinancialDocumentType.Unknown;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Ofx;
    public string LayoutVersion => "ofx-sgml";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
        => format == FamilyFinance.Core.Enums.DocumentFormat.Ofx ? 0.9m : 0m;

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        using var memory = new MemoryStream();
        await request.Content.CopyToAsync(memory, cancellationToken);
        var raw = DocumentTextDecoder.Decode(memory.ToArray());
        var normalized = NormalizeBrazilianAmounts(raw);

        try
        {
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(normalized));
            var document = OfxDocument.Load(stream);
            return ApplyBbInvoiceForeignCurrency(
                CorrectDescriptions(CorrectAmounts(FromOfxNet(document, raw), raw), raw),
                raw);
        }
        catch (Exception)
        {
            return ApplyBbInvoiceForeignCurrency(FromStandardTags(raw), raw);
        }
    }

    private static ParseResult FromOfxNet(OfxDocument document, string raw)
    {
        var transactions = new List<ParsedTransaction>();
        var documentType = FinancialDocumentType.BankStatement;
        string? accountHint = null;

        foreach (var statement in document.GetStatements())
        {
            if (statement is OfxCreditCardStatement)
            {
                documentType = FinancialDocumentType.CreditCardInvoice;
            }

            accountHint ??= TryAccountHint(statement);
            var list = statement.TransactionList?.Transactions;
            if (list is null)
            {
                continue;
            }

            foreach (var item in list)
            {
                var description = FirstNonEmpty(item.Name, item.Memo, item.Memo2, item.FitId) ?? "Lançamento OFX";
                var sourceType = item.TxType.ToString();
                var classified = TransactionClassifier.Classify(item.Amount, sourceType, documentType);
                transactions.Add(new ParsedTransaction(
                    string.IsNullOrWhiteSpace(item.FitId) ? null : item.FitId,
                    DateOnly.FromDateTime(item.DatePosted.DateTime),
                    DateOnly.FromDateTime(item.DatePosted.DateTime),
                    description,
                    item.Amount,
                    "BRL",
                    classified.Kind,
                    null,
                    null,
                    null,
                    sourceType));
            }
        }

        if (transactions.Count == 0)
        {
            return FromStandardTags(raw);
        }

        var tagged = FromStandardTags(raw);
        var rejected = tagged.RejectedLines ?? [];
        var warnings = rejected.Count == 0
            ? Array.Empty<string>()
            : new[] { "Há lançamentos OFX que não foram interpretados e precisam de revisão." };
        return new ParseResult(
            documentType,
            DetectInstitution(raw),
            accountHint,
            transactions,
            warnings,
            false,
            false,
            null,
            null,
            rejected,
            ReadDeclaredBalances(raw));
    }

    private static ParseResult ApplyBbInvoiceForeignCurrency(ParseResult result, string raw)
    {
        if (result.DocumentType != FinancialDocumentType.CreditCardInvoice
            || !string.Equals(result.InstitutionCode, "BB", StringComparison.OrdinalIgnoreCase)
            || result.Transactions.Count == 0)
        {
            return result;
        }

        var defaultCurrency = (ReadTag(raw, "CURDEF") ?? "BRL").Trim().ToUpperInvariant();
        var blocks = StmtTrnRegex().Matches(raw).Cast<Match>().Select(match => match.Value).ToList();
        if (blocks.Count == 0)
        {
            blocks = UnclosedStmtTrnRegex().Matches(raw).Cast<Match>().Select(match => match.Value).ToList();
        }

        var byFitId = blocks
            .Select(block => (FitId: ReadTag(block, "FITID"), Block: block))
            .Where(item => !string.IsNullOrWhiteSpace(item.FitId))
            .GroupBy(item => item.FitId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Block, StringComparer.OrdinalIgnoreCase);

        var converted = result.Transactions.Select((transaction, index) =>
        {
            string? block = null;
            if (!string.IsNullOrWhiteSpace(transaction.ExternalId))
            {
                byFitId.TryGetValue(transaction.ExternalId, out block);
            }

            block ??= index < blocks.Count ? blocks[index] : null;
            if (block is null)
            {
                return transaction;
            }

            var currency = ReadTag(block, "CURSYM")?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(currency) || currency == defaultCurrency)
            {
                return transaction;
            }

            var original = transaction.SignedAmount;
            var originalLabel = Math.Abs(original).ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            if (!TryParseRate(ReadTag(block, "CURRATE"), out var rate))
            {
                return transaction with
                {
                    Note = $"{InternationalInvoiceNote.Prefix} {originalLabel} {currency}, cotação OFX ausente. Informe o valor em reais da fatura."
                };
            }

            var signed = decimal.Round(original * rate, 2, MidpointRounding.AwayFromZero);
            var rateLabel = rate.ToString("0.########", CultureInfo.GetCultureInfo("pt-BR"));
            return transaction with
            {
                SignedAmount = signed,
                Currency = defaultCurrency,
                Note = $"{InternationalInvoiceNote.Prefix} {originalLabel} {currency}, cotação OFX {rateLabel}. Confira o valor em reais com a fatura."
            };
        }).ToList();

        return result with { Transactions = converted };
    }

    private static bool TryParseRate(string? raw, out decimal rate)
    {
        rate = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var value = raw.Trim().Replace(',', '.');
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out rate) && rate > 0;
    }

    private static ParseResult CorrectAmounts(ParseResult result, string raw)
    {
        var amounts = AmountTagRegex().Matches(raw)
            .Select(match => BrazilianMoneyParser.TryParse(match.Groups[1].Value, out var amount) ? amount : (decimal?)null)
            .Where(amount => amount.HasValue)
            .Select(amount => amount!.Value)
            .ToList();

        if (amounts.Count != result.Transactions.Count)
        {
            var fallback = FromStandardTags(raw);
            return fallback.Transactions.Count > 0 || (fallback.RejectedLines?.Count ?? 0) > 0 ? fallback : result;
        }

        var corrected = result.Transactions.Select((transaction, index) =>
        {
            return transaction with
            {
                SignedAmount = amounts[index]
            };
        }).ToList();

        return result with { Transactions = corrected };
    }

    private static ParseResult CorrectDescriptions(ParseResult result, string raw)
    {
        var tagged = FromStandardTags(raw);
        if (tagged.Transactions.Count == 0)
        {
            return result;
        }

        var byFitId = tagged.Transactions
            .Where(x => !string.IsNullOrWhiteSpace(x.ExternalId))
            .GroupBy(x => x.ExternalId!)
            .ToDictionary(group => group.Key, group => group.First());

        var corrected = result.Transactions.Select((transaction, index) =>
        {
            ParsedTransaction? source = null;
            if (!string.IsNullOrWhiteSpace(transaction.ExternalId))
            {
                byFitId.TryGetValue(transaction.ExternalId, out source);
            }

            source ??= index < tagged.Transactions.Count ? tagged.Transactions[index] : null;
            return source is null
                ? transaction
                : transaction with { Description = source.Description };
        }).ToList();

        return result with { Transactions = corrected };
    }

    private static ParseResult FromStandardTags(string raw)
    {
        var transactions = new List<ParsedTransaction>();
        var documentType = raw.Contains("CCSTMTRS", StringComparison.OrdinalIgnoreCase)
            || raw.Contains("CREDITCARDMSGSRSV1", StringComparison.OrdinalIgnoreCase)
            ? FinancialDocumentType.CreditCardInvoice
            : FinancialDocumentType.BankStatement;

        var blocks = StmtTrnRegex().Matches(raw).Cast<Match>().Select(match => match.Value).ToList();
        if (blocks.Count == 0)
        {
            blocks = UnclosedStmtTrnRegex().Matches(raw).Cast<Match>().Select(match => match.Value).ToList();
        }

        var rejected = new List<RejectedParseLine>();
        var blockNumber = 0;
        foreach (var block in blocks)
        {
            blockNumber++;
            var dateRaw = ReadTag(block, "DTPOSTED") ?? ReadTag(block, "DTUSER");
            var amountRaw = ReadTag(block, "TRNAMT");
            var description = System.Net.WebUtility.HtmlDecode(
                FirstNonEmpty(ReadTag(block, "NAME"), ReadTag(block, "MEMO"), ReadTag(block, "FITID")) ?? "Lançamento OFX");
            var content = string.Join(" | ", new[] { dateRaw, description, amountRaw }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (!BrazilianDateParser.TryParse(dateRaw, out var date))
            {
                rejected.Add(new RejectedParseLine(blockNumber, content, "Data OFX inválida."));
                continue;
            }

            if (!BrazilianMoneyParser.TryParse(amountRaw, out var amount))
            {
                rejected.Add(new RejectedParseLine(blockNumber, content, "Valor OFX inválido."));
                continue;
            }

            var sourceType = ReadTag(block, "TRNTYPE");
            var classified = TransactionClassifier.Classify(amount, sourceType, documentType);
            transactions.Add(new ParsedTransaction(
                ReadTag(block, "FITID"),
                date,
                date,
                description,
                amount,
                "BRL",
                classified.Kind,
                null,
                null,
                null,
                sourceType));
        }

        var warnings = new List<string>();
        if (transactions.Count == 0)
        {
            warnings.Add("Nenhuma transação OFX padrão foi encontrada.");
        }

        if (rejected.Count > 0)
        {
            warnings.Add("Há lançamentos OFX que não foram interpretados e precisam de revisão.");
        }

        return new ParseResult(
            documentType,
            DetectInstitution(raw),
            ReadTag(raw, "ACCTID"),
            transactions,
            warnings,
            false,
            false,
            null,
            null,
            rejected,
            ReadDeclaredBalances(raw));
    }

    private static DeclaredBalances? ReadDeclaredBalances(string raw)
    {
        var ledger = ReadAggregate(raw, "LEDGERBAL");
        var available = ReadAggregate(raw, "AVAILBAL");
        decimal? closing = null;
        DateOnly? closingDate = null;
        decimal? availableBalance = null;

        if (ledger is not null && BrazilianMoneyParser.TryParse(ReadTag(ledger, "BALAMT"), out var ledgerAmount))
        {
            closing = ledgerAmount;
            if (BrazilianDateParser.TryParse(ReadTag(ledger, "DTASOF"), out var date))
            {
                closingDate = date;
            }
        }

        if (available is not null && BrazilianMoneyParser.TryParse(ReadTag(available, "BALAMT"), out var availableAmount))
        {
            availableBalance = availableAmount;
        }

        DateOnly? coverageStart = null;
        DateOnly? coverageEnd = null;
        if (BrazilianDateParser.TryParse(ReadTag(raw, "DTSTART"), out var start)
            && BrazilianDateParser.TryParse(ReadTag(raw, "DTEND"), out var end))
        {
            coverageStart = start;
            coverageEnd = end;
        }

        if (closing is null && availableBalance is null && coverageStart is null)
        {
            return null;
        }

        return new DeclaredBalances(null, closing, closingDate, availableBalance, coverageStart, coverageEnd);
    }

    private static string? ReadAggregate(string source, string tag)
    {
        var match = Regex.Match(
            source,
            $"<{tag}>([\\s\\S]*?)(?=</{tag}>|<AVAILBAL>|<LEDGERBAL>|</STMTRS>|</CCSTMTRS>|$)",
            RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? TryAccountHint(object statement)
    {
        var account = statement.GetType().GetProperty("Account")?.GetValue(statement);
        return account?.GetType().GetProperty("AccountNumber")?.GetValue(account)?.ToString()
            ?? account?.GetType().GetProperty("AccountId")?.GetValue(account)?.ToString();
    }

    private static string? DetectInstitution(string raw)
    {
        var org = ReadTag(raw, "ORG") ?? string.Empty;
        var bankId = ReadTag(raw, "BANKID") ?? string.Empty;
        if (bankId is "001" or "1" || org.Contains("BRASIL", StringComparison.OrdinalIgnoreCase))
        {
            return "BB";
        }

        if (bankId is "237" || org.Contains("BRADESCO", StringComparison.OrdinalIgnoreCase))
        {
            return "BRADESCO";
        }

        if (bankId is "348" || org.Contains("XP", StringComparison.OrdinalIgnoreCase))
        {
            return "XP";
        }

        if (bankId is "077" || org.Contains("INTER", StringComparison.OrdinalIgnoreCase))
        {
            return "INTER";
        }

        return null;
    }

    private static string NormalizeBrazilianAmounts(string raw)
        => AmountTagRegex().Replace(raw, match =>
        {
            var value = match.Groups[1].Value.Trim();
            if (value.Contains(',') && !value.Contains('.'))
            {
                value = value.Replace(',', '.');
            }

            return $"<TRNAMT>{value}";
        });

    private static string? ReadTag(string source, string tag)
    {
        var match = Regex.Match(source, $"<{tag}>([^<\\r\\n]+)", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    [GeneratedRegex(@"<STMTTRN>[\s\S]*?</STMTTRN>", RegexOptions.IgnoreCase)]
    private static partial Regex StmtTrnRegex();

    [GeneratedRegex(@"<STMTTRN>[\s\S]*?(?=<STMTTRN>|</BANKTRANLIST>|$)", RegexOptions.IgnoreCase)]
    private static partial Regex UnclosedStmtTrnRegex();

    [GeneratedRegex(@"<TRNAMT>([^<\r\n]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AmountTagRegex();
}
