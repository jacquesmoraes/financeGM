using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record UnavailableSectionDto(bool Available, string Note);

public sealed record ReportTraceLineDto(
    Guid TransactionId,
    DateOnly TransactionDate,
    string CompetenceMonth,
    string OriginalDescription,
    decimal Amount,
    CashDirection Direction,
    string Currency,
    TransactionKind Kind,
    Guid? CategoryId,
    string? CategoryName,
    Guid? AccountId,
    string? AccountName,
    Guid? CreditCardId,
    string? CreditCardName,
    Guid? ImportedDocumentId,
    string? OriginalFileName,
    Guid? ImportRecordId,
    Guid? ImportBatchId,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record AnnualMonthStatusDto(
    string CompetenceMonth,
    string Status,
    decimal Income,
    decimal Expenses,
    decimal DocumentCoveragePercent,
    int PendingReviewCount);

public sealed record FinancialReportDto(
    string Kind,
    string PeriodLabel,
    DateOnly From,
    DateOnly To,
    string View,
    string DateBasis,
    bool HasTransactions,
    bool IndicatorsPartial,
    IReadOnlyList<string> Notes,
    decimal Income,
    decimal Expenses,
    decimal Result,
    decimal CashInflow,
    decimal CashOutflow,
    decimal CashMovement,
    decimal Contributions,
    decimal GrossContributions,
    decimal ExternalRedemptions,
    decimal CardExpenses,
    decimal InvoiceTotal,
    decimal FutureCommitment,
    PeriodComparisonDto Previous,
    IReadOnlyList<MonthlyPointDto> Monthly,
    IReadOnlyList<CategorySliceDto> ExpensesByCategory,
    DataQualityDto? Quality,
    string? CloseStatus,
    IReadOnlyList<AnnualMonthStatusDto> Months,
    IReadOnlyList<ReportTraceLineDto> Lines,
    BudgetReportSectionDto Budget,
    InvestmentReportSectionDto Investments,
    NetWorthReportSectionDto NetWorth,
    GoalsReportSectionDto Goals);

public sealed record MovementExportDto(
    DateOnly From,
    DateOnly To,
    string View,
    IReadOnlyList<ReportTraceLineDto> Items);
