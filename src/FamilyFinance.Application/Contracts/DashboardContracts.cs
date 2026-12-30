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
    Guid? CategoryId);

public sealed record PeriodComparisonDto(
    DateOnly From,
    DateOnly To,
    decimal Income,
    decimal Expenses,
    decimal Result,
    decimal? IncomeChangePercent,
    decimal? ExpenseChangePercent);

public sealed record MonthlyPointDto(int Year, int Month, decimal Income, decimal Expenses);

public sealed record CategorySliceDto(Guid? CategoryId, string Name, decimal Amount, decimal SharePercent);

public sealed record DashboardDto(
    DateOnly From,
    DateOnly To,
    decimal Income,
    decimal Expenses,
    decimal Result,
    decimal Contributions,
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
    IReadOnlyList<string> IndicatorNotes);

public sealed record ExpensesAnalysisDto(
    string CompetenceMonth,
    decimal Total,
    decimal PreviousTotal,
    decimal? ChangePercent,
    bool HasTransactions,
    IReadOnlyList<CategorySliceDto> ByCategory,
    IReadOnlyList<TransactionDto> Items);
