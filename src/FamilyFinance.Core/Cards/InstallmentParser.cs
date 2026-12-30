using System.Text.RegularExpressions;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Core.Cards;

public sealed record InstallmentMatch(int Number, int Total, string Stem);

public static partial class InstallmentParser
{
    public static InstallmentMatch? Parse(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var labeled = LabeledPattern().Match(description);
        if (labeled.Success && TryMatch(labeled, description, out var labeledMatch))
        {
            return labeledMatch;
        }

        var trailing = TrailingPattern().Match(description);
        return trailing.Success && TryMatch(trailing, description, out var trailingMatch)
            ? trailingMatch
            : null;
    }

    public static string Stem(string description)
    {
        var match = Parse(description);
        var source = match?.Stem ?? description;
        return DescriptionNormalizer.Normalize(source);
    }

    private static bool TryMatch(Match match, string description, out InstallmentMatch? result)
    {
        result = null;
        if (!int.TryParse(match.Groups["number"].Value, out var number)
            || !int.TryParse(match.Groups["total"].Value, out var total)
            || total is < 2 or > 48
            || number < 1
            || number > total)
        {
            return false;
        }

        var stem = description.Remove(match.Index, match.Length).Trim();
        result = new InstallmentMatch(number, total, stem);
        return true;
    }

    [GeneratedRegex(@"\bPARC(?:ELA)?\.?\s*(?<number>\d{1,2})\s*(?:/|DE)\s*(?<total>\d{1,2})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabeledPattern();

    [GeneratedRegex(@"\s(?<number>\d{1,2})\s*/\s*(?<total>\d{1,2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingPattern();
}
