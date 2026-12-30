namespace FamilyFinance.Application.Contracts;

public sealed record DashboardFilter(
    int? Year,
    int? Month,
    DateOnly? From,
    DateOnly? To,
    Guid? HolderUserId,
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId,
    Guid? CategoryId,
    string? View = null);

public sealed record PeriodComparisonDto(
    DateOnly From,
    DateOnly To,
    decimal Income,
    decimal Expenses,
    decimal Result,
    decimal? IncomeChangePercent,
    decimal? ExpenseChangePercent,
    bool PreviousHasCoverage,
    bool IsComparable,
    string? Note);

public sealed record MonthlyPointDto(int Year, int Month, decimal Income, decimal Expenses);

public sealed record CategorySliceDto(Guid? CategoryId, string Name, decimal Amount, decimal SharePercent);

public sealed record DashboardDto(
    DateOnly From,
    DateOnly To,
    decimal Income,
    decimal Expenses,
    decimal Result,
    decimal Contributions,
    decimal GrossContributions,
    decimal ExternalRedemptions,
    bool ContributionsPartial,
    int ContributionPendingCount,
    decimal CardExpenses,
    decimal InvoiceTotal,
    decimal FutureCommitment,
    decimal? AvailableBalance,
    int AccountsWithBalance,
    int PendingReviewCount,
    int TransactionCount,
    bool HasTransactions,
    PeriodComparisonDto Previous,
    IReadOnlyList<MonthlyPointDto> Monthly,
    IReadOnlyList<CategorySliceDto> ExpensesByCategory,
    IReadOnlyList<string> IndicatorNotes,
    string View,
    string DateBasis,
    decimal CashInflow,
    decimal CashOutflow,
    decimal CashMovement,
    decimal? DeclaredClosingBalance,
    decimal? BankAvailableBalance,
    DateOnly? BalanceReferenceDate,
    string BalanceKind,
    int AccountsWithAvailableBalance,
    bool IndicatorsPartial,
    int UnknownNatureCount,
    int MissingDocumentCount,
    bool InvoiceTotalApplies,
    bool FutureCommitmentIsCurrent,
    string PeriodLabel);

public sealed record ExpensesAnalysisDto(
    string CompetenceMonth,
    decimal Total,
    decimal PreviousTotal,
    decimal? ChangePercent,
    bool HasTransactions,
    IReadOnlyList<CategorySliceDto> ByCategory,
    IReadOnlyList<TransactionDto> Items,
    bool PreviousHasCoverage,
    bool IsPartial,
    IReadOnlyList<string> Notes);
