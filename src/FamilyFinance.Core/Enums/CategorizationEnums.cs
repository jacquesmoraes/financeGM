namespace FamilyFinance.Core.Enums;

public enum RuleMatchType
{
    Exact = 1,
    Contains = 2,
    StartsWith = 3,
    Regex = 4
}

public enum CategorizationSource
{
    None = 0,
    UserRule = 1,
    Merchant = 2,
    ExactDescription = 3,
    Keyword = 4,
    FuzzyMerchant = 5,
    ExternalProvider = 6,
    Manual = 7
}

public enum ReconciliationKind
{
    InvoicePayment = 1,
    InternalTransfer = 2
}

public enum ReconciliationStatus
{
    Suggested = 1,
    Confirmed = 2,
    Rejected = 3,
    Undone = 4,
    Invalidated = 5
}

public enum MerchantOrigin
{
    Manual = 1,
    Rule = 2
}
