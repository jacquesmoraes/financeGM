using System.Globalization;

namespace FamilyFinance.Core.Import;

public static class BrazilianDateParser
{
    private static readonly string[] Formats =
    [
        "dd/MM/yyyy",
        "d/M/yyyy",
        "dd/MM/yy",
        "yyyy-MM-dd",
        "yyyyMMdd",
        "dd-MM-yyyy",
        "dd.MM.yyyy"
    ];

    public static bool TryParse(string? raw, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var value = raw.Trim();
        if (value.Length >= 8 && value[..8].All(char.IsDigit))
        {
            value = value[..8];
        }

        return DateOnly.TryParseExact(value, Formats, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out date)
            || DateOnly.TryParse(value, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out date);
    }
}
