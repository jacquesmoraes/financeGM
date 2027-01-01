namespace FamilyFinance.Core.Import;

public static class InternationalInvoiceNote
{
    public const string Prefix = "Compra internacional:";

    public static bool Matches(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.StartsWith(Prefix, StringComparison.Ordinal);

    public static string? Extract(string? text)
    {
        if (!Matches(text))
        {
            return null;
        }

        var value = text!;
        var cut = value.IndexOf(" Possível ", StringComparison.Ordinal);
        return cut > 0 ? value[..cut].Trim() : value.Trim();
    }

    public static string Combine(string? international, string extra)
    {
        if (string.IsNullOrWhiteSpace(international))
        {
            return extra;
        }

        return extra.Contains(international, StringComparison.Ordinal)
            ? extra
            : $"{international} {extra}";
    }
}
