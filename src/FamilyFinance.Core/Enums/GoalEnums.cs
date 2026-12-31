namespace FamilyFinance.Core.Enums;

public enum GoalKind
{
    Financial = 1,
    Qualitative = 2,
    Recurring = 3
}

public enum GoalMetric
{
    Manual = 1,
    MonthlyExpenses = 2,
    MonthlyContributions = 3,
    AnnualContributions = 4,
    LiabilityPayoff = 5,
    NetWorth = 6,
    EmergencyReserve = 7
}

public enum GoalStatus
{
    Open = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

public enum GoalRecurrence
{
    None = 1,
    Monthly = 2
}
