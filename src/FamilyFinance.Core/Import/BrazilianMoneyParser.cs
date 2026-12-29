using System.Globalization;

namespace FamilyFinance.Core.Import;

public static partial class BrazilianMoneyParser
{
    public static bool TryParse(string? raw, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var value = raw.Trim()
            .Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty)
            .Replace("\u00a0", string.Empty);

        var negative = value.StartsWith('-') || value.StartsWith('(') && value.EndsWith(')');
        value = value.Trim('(', ')', '+', '-');

        if (value.Contains(',') && value.Contains('.'))
        {
            value = value.LastIndexOf(',') > value.LastIndexOf('.')
                ? value.Replace(".", string.Empty).Replace(',', '.')
                : value.Replace(",", string.Empty);
        }
        else if (value.Contains(','))
        {
            value = value.Replace(',', '.');
        }

        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
        {
            return false;
        }

        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (negative)
        {
            amount = -Math.Abs(amount);
        }

        return true;
    }
}
