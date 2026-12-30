using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FamilyFinance.Core.Import;

public static class TransactionFingerprint
{
    public static string Create(
        Guid workspaceId,
        Guid? accountId,
        Guid? creditCardId,
        DateOnly date,
        decimal amount,
        string normalizedDescription,
        string? externalId,
        string? currency = "BRL",
        string? direction = null,
        string? competenceMonth = null,
        int? installmentNumber = null,
        int? installmentTotal = null)
    {
        var source = string.Join('|',
            workspaceId,
            accountId?.ToString() ?? "-",
            creditCardId?.ToString() ?? "-",
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            amount.ToString("0.00", CultureInfo.InvariantCulture),
            normalizedDescription,
            externalId ?? string.Empty,
            string.IsNullOrWhiteSpace(currency) ? "BRL" : currency.Trim().ToUpperInvariant(),
            direction ?? string.Empty,
            competenceMonth ?? string.Empty,
            installmentNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            installmentTotal?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);

        return Hash(source);
    }

    public static string CreateLegacy(
        Guid workspaceId,
        Guid? accountId,
        Guid? creditCardId,
        DateOnly date,
        decimal amount,
        string normalizedDescription,
        string? externalId)
        => CreateLegacy(workspaceId, accountId, creditCardId, date, amount, normalizedDescription, externalId, CultureInfo.CurrentCulture);

    public static string CreateLegacyInvariant(
        Guid workspaceId,
        Guid? accountId,
        Guid? creditCardId,
        DateOnly date,
        decimal amount,
        string normalizedDescription,
        string? externalId)
        => CreateLegacy(workspaceId, accountId, creditCardId, date, amount, normalizedDescription, externalId, CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> Candidates(
        Guid workspaceId,
        Guid? accountId,
        Guid? creditCardId,
        DateOnly date,
        decimal amount,
        string normalizedDescription,
        string? externalId,
        string? currency,
        string? direction,
        string? competenceMonth,
        int? installmentNumber,
        int? installmentTotal)
    {
        return
        [
            Create(workspaceId, accountId, creditCardId, date, amount, normalizedDescription, externalId, currency, direction, competenceMonth, installmentNumber, installmentTotal),
            CreateLegacy(workspaceId, accountId, creditCardId, date, amount, normalizedDescription, externalId),
            CreateLegacyInvariant(workspaceId, accountId, creditCardId, date, amount, normalizedDescription, externalId)
        ];
    }

    private static string CreateLegacy(
        Guid workspaceId,
        Guid? accountId,
        Guid? creditCardId,
        DateOnly date,
        decimal amount,
        string normalizedDescription,
        string? externalId,
        CultureInfo culture)
    {
        var source = string.Join('|',
            workspaceId,
            accountId?.ToString() ?? "-",
            creditCardId?.ToString() ?? "-",
            date.ToString("yyyy-MM-dd", culture),
            amount.ToString("0.00", culture),
            normalizedDescription,
            externalId ?? string.Empty);

        return Hash(source);
    }

    private static string Hash(string source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
}
