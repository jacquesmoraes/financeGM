namespace FamilyFinance.Application.Contracts;

public sealed record BudgetCategoryLimitInput(Guid CategoryId, decimal? LimitAmount);

public sealed record UpsertBudgetRequest(
    string CompetenceMonth,
    decimal? FamilyExpenseLimit,
    decimal? MonthlyContributionTarget,
    decimal? AnnualContributionTarget,
    IReadOnlyList<BudgetCategoryLimitInput> CategoryLimits);

public sealed record BudgetCategoryStatusDto(
    Guid CategoryId,
    Guid? ParentId,
    string Name,
    string DisplayName,
    decimal? Planned,
    decimal Realized,
    decimal? Remaining,
    decimal? ConsumedPercent,
    bool OverBudget);

public sealed record BudgetMonthPointDto(
    string CompetenceMonth,
    decimal? PlannedExpenses,
    decimal RealizedExpenses,
    decimal RealizedContributions);

public sealed record BudgetOverviewDto(
    string CompetenceMonth,
    int Year,
    bool HasBudget,
    bool HasTransactions,
    bool IndicatorsPartial,
    decimal? FamilyExpenseLimit,
    decimal RealizedExpenses,
    decimal? RemainingExpenses,
    decimal? ExpenseConsumedPercent,
    bool ExpensesOverBudget,
    decimal? ProjectedExpenses,
    string? ProjectionNote,
    decimal? MonthlyContributionTarget,
    decimal RealizedContributions,
    decimal? RemainingContributions,
    decimal? ContributionConsumedPercent,
    decimal? AnnualContributionTarget,
    decimal RealizedAnnualContributions,
    decimal? RemainingAnnualContributions,
    decimal? AnnualContributionConsumedPercent,
    IReadOnlyList<BudgetCategoryStatusDto> Categories,
    IReadOnlyList<BudgetCategoryStatusDto> OverBudgetCategories,
    IReadOnlyList<BudgetMonthPointDto> Evolution,
    IReadOnlyList<string> Notes,
    bool MonthClosed,
    bool YearClosed);

public sealed record BudgetReportSectionDto(
    bool Available,
    string Note,
    decimal? PlannedExpenses,
    decimal RealizedExpenses,
    decimal? RemainingExpenses,
    decimal? ExpenseConsumedPercent,
    decimal? PlannedContributions,
    decimal RealizedContributions,
    decimal? AnnualContributionTarget,
    decimal RealizedAnnualContributions);
