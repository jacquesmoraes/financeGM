using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Import;

public sealed record DocumentBalanceCheckResult(
    BalanceValidationStatus Status,
    decimal MovementNet,
    decimal? ExpectedClosingBalance,
    decimal? Divergence);

public static class DocumentBalanceCheck
{
    public static DocumentBalanceCheckResult Evaluate(
        decimal? openingBalance,
        decimal? closingBalance,
        IEnumerable<decimal> signedAmounts)
    {
        var movementNet = Round(signedAmounts.Sum());
        if (openingBalance is null && closingBalance is null)
        {
            return new DocumentBalanceCheckResult(BalanceValidationStatus.NotProvided, movementNet, null, null);
        }

        if (openingBalance is null || closingBalance is null)
        {
            return new DocumentBalanceCheckResult(BalanceValidationStatus.DeclaredOnly, movementNet, null, null);
        }

        var expected = Round(openingBalance.Value + movementNet);
        var divergence = Round(closingBalance.Value - expected);
        var status = divergence == 0 ? BalanceValidationStatus.Matched : BalanceValidationStatus.Divergent;
        return new DocumentBalanceCheckResult(status, movementNet, expected, divergence);
    }

    private static decimal Round(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
