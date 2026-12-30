using System.Globalization;
using System.Text;
using FamilyFinance.Application.Import;

namespace FamilyFinance.Infrastructure.Import;

public static class CsvHeaderMatcher
{
    private static readonly string[] DateAliases = ["data", "date", "dtposted", "data lancamento", "datalancamento", "dt"];
    private static readonly string[] DescriptionAliases = ["descricao", "description", "historico", "memo", "name", "lancamento", "estabelecimento"];
    private static readonly string[] AmountAliases = ["valor", "amount", "trnamt", "value"];
    private static readonly string[] DebitAliases = ["debito", "debit", "saida"];
    private static readonly string[] CreditAliases = ["credito", "credit", "entrada"];
    private static readonly string[] ExternalIdAliases = ["fitid", "id", "identificador", "documento"];
    private static readonly string[] BalanceAliases = ["saldo", "balance", "saldodia", "saldofinal"];

    public static CsvColumnMapping? TryMatch(IReadOnlyList<string> headers)
    {
        var date = Find(headers, DateAliases);
        var description = Find(headers, DescriptionAliases);
        var amount = Find(headers, AmountAliases);
        var debit = Find(headers, DebitAliases);
        var credit = Find(headers, CreditAliases);
        var externalId = Find(headers, ExternalIdAliases);
        var balance = Find(headers, BalanceAliases);

        if (date is null || description is null)
        {
            return null;
        }

        if (amount is null && debit is null && credit is null)
        {
            return null;
        }

        return new CsvColumnMapping(date, description, amount, debit, credit, externalId, balance);
    }

    public static string NormalizeHeader(string header)
    {
        var decomposed = header.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark
                && char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
            else if (char.IsWhiteSpace(character))
            {
                builder.Append(' ');
            }
        }

        return string.Join(' ', builder.ToString().Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string? Find(IReadOnlyList<string> headers, IReadOnlyList<string> aliases)
    {
        foreach (var header in headers)
        {
            var normalized = NormalizeHeader(header).Replace(" ", string.Empty);
            if (aliases.Any(alias => NormalizeHeader(alias).Replace(" ", string.Empty) == normalized))
            {
                return header;
            }
        }

        return null;
    }
}
