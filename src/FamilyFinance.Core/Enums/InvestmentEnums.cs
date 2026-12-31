namespace FamilyFinance.Core.Enums;

public enum InvestmentMovementKind
{
    Contribution = 1,
    ExternalRedemption = 2,
    Application = 3,
    InternalRedemption = 4,
    Yield = 5,
    Dividend = 6,
    Maturity = 7,
    Transfer = 8,
    Other = 9
}

public enum PositionCompleteness
{
    Complete = 1,
    IncompleteUnrecognizedSection = 2,
    ManuallyValidated = 3
}
