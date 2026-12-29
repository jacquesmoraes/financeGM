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
        string? externalId)
    {
        var source = string.Join('|',
            workspaceId,
            accountId?.ToString() ?? "-",
            creditCardId?.ToString() ?? "-",
            date.ToString("yyyy-MM-dd"),
            amount.ToString("0.00"),
            normalizedDescription,
            externalId ?? string.Empty);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
    }
}
