namespace FamilyFinance.Core.Closing;

public static class FinancialValidity
{
    public static bool AppliesToMonth(
        string month,
        string? validFromMonth,
        string? validToMonth,
        bool isActive,
        DateTimeOffset updatedAt)
    {
        if (!string.IsNullOrWhiteSpace(validFromMonth) && string.CompareOrdinal(month, validFromMonth) < 0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(validToMonth) && string.CompareOrdinal(month, validToMonth) > 0)
        {
            return false;
        }

        if (isActive)
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(validToMonth))
        {
            return true;
        }

        var updatedMonth = $"{updatedAt.UtcDateTime.Year:D4}-{updatedAt.UtcDateTime.Month:D2}";
        return string.CompareOrdinal(updatedMonth, month) >= 0;
    }

    public static bool IsMonth(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length == 7
        && value[4] == '-'
        && int.TryParse(value[..4], out _)
        && int.TryParse(value[5..], out var month)
        && month is >= 1 and <= 12;
}
