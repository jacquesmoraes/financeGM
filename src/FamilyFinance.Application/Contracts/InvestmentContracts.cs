using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record InvestmentHoldingDto(
    Guid AssetId,
    Guid AccountId,
    string AccountName,
    Guid InstitutionId,
    string InstitutionName,
    Guid? HolderUserId,
    string Name,
    string AssetClass,
    DateOnly ReferenceDate,
    decimal? Quantity,
    decimal? AppliedAmount,
    decimal MarketValue,
    decimal? NetAmount,
    decimal? AllocationPercent,
    Guid? ImportedDocumentId,
    string? OriginalFileName);

public sealed record InvestmentSliceDto(string Name, decimal Amount, decimal SharePercent);

public sealed record InvestmentEvolutionPointDto(
    DateOnly ReferenceDate,
    decimal MarketValue,
    decimal? AppliedAmount,
    decimal ContributedCapital);

public sealed record InvestmentMovementDto(
    Guid Id,
    DateOnly TransactionDate,
    string Description,
    decimal Amount,
    CashDirection Direction,
    InvestmentMovementKind Kind,
    string AccountName,
    Guid? TransactionId,
    Guid? ImportedDocumentId,
    string? OriginalFileName);

public sealed record InvestmentOverviewDto(
    DateOnly? AsOf,
    bool HasPositions,
    bool IndicatorsPartial,
    decimal MarketValue,
    decimal? AppliedAmount,
    decimal AvailableCash,
    decimal FinancialWealth,
    decimal GrossContributions,
    decimal ExternalRedemptions,
    decimal NetContributions,
    decimal Yields,
    decimal Dividends,
    decimal? PeriodGain,
    decimal? PeriodReturnPercent,
    string? ReturnNote,
    IReadOnlyList<InvestmentHoldingDto> Holdings,
    IReadOnlyList<InvestmentSliceDto> ByClass,
    IReadOnlyList<InvestmentSliceDto> ByInstitution,
    IReadOnlyList<InvestmentEvolutionPointDto> Evolution,
    IReadOnlyList<InvestmentMovementDto> Movements,
    IReadOnlyList<string> Notes);

public sealed record InvestmentReportSectionDto(
    bool Available,
    string Note,
    decimal? MarketValue,
    decimal? AppliedAmount,
    decimal? FinancialWealth,
    decimal NetContributions,
    decimal? PeriodGain,
    decimal? PeriodReturnPercent);
