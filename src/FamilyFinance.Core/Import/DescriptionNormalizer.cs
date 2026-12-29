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

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
