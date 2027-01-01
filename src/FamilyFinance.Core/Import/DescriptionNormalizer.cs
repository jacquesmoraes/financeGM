using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FamilyFinance.Core.Import;

public static partial class DescriptionNormalizer
{
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var decomposed = raw.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        var collapsed = Whitespace().Replace(builder.ToString().Normalize(NormalizationForm.FormC), " ");
        return collapsed.Trim();
    }

    public static string StableKey(string? raw)
    {
        var normalized = Normalize(raw);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var withoutDates = DateToken().Replace(normalized, " ");
        var withoutTimes = TimeToken().Replace(withoutDates, " ");
        var withoutSlashIds = SlashId().Replace(withoutTimes, " ");
        var withoutCnpj = Cnpj().Replace(withoutSlashIds, " ");
        var withoutCpf = Cpf().Replace(withoutCnpj, " ");
        var withoutIds = LongId().Replace(withoutCpf, " ");
        var collapsed = Whitespace().Replace(withoutIds, " ").Trim();
        collapsed = Separator().Replace(collapsed, " - ").Trim(' ', '-', '/');
        return Whitespace().Replace(collapsed, " ").Trim();
    }

    public static bool IsUsableLearningKey(string? raw)
    {
        var key = StableKey(raw);
        return key.Length >= 3 && !FinancialNatureRules.IsGenericLearningText(key);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\b\d{2}/\d{2}(?:/\d{2,4})?\b")]
    private static partial Regex DateToken();

    [GeneratedRegex(@"\b\d{3}/\d{3}\b")]
    private static partial Regex SlashId();

    [GeneratedRegex(@"\b\d{1,2}:\d{2}(?::\d{2})?\b")]
    private static partial Regex TimeToken();

    [GeneratedRegex(@"\b\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}\b")]
    private static partial Regex Cnpj();

    [GeneratedRegex(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"\b\d{11,14}\b")]
    private static partial Regex LongId();

    [GeneratedRegex(@"\s*-\s*")]
    private static partial Regex Separator();
}
