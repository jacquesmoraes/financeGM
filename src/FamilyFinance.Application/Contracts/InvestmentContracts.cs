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
    bool HasIncompletePositions,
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
    decimal AccumulatedNetContributions,
    decimal? PeriodGain,
    decimal? PeriodReturnPercent);

public sealed record PositionReplacementHoldingDto(
    string Name,
    decimal MarketValue,
    decimal? Quantity,
    decimal? AppliedAmount);

public sealed record PositionReplacementItemDto(
    Guid AccountId,
    string AccountName,
    DateOnly ReferenceDate,
    bool RequiresReplacement,
    decimal CurrentMarketValue,
    decimal IncomingMarketValue,
    IReadOnlyList<PositionReplacementHoldingDto> CurrentHoldings,
    IReadOnlyList<PositionReplacementHoldingDto> IncomingHoldings);

public sealed record PositionReplacementPreviewDto(
    bool RequiresReplacement,
    IReadOnlyList<PositionReplacementItemDto> Items);

public sealed record PositionSnapshotHistoryDto(
    Guid Id,
    Guid AccountId,
    string AccountName,
    DateOnly ReferenceDate,
    bool IsCurrent,
    bool IsReversed,
    string Completeness,
    DateTimeOffset CreatedAt,
    decimal MarketValue);

public sealed record ValidatePositionCompletenessRequest(
    string Reason,
    string Evidence,
    Guid? DocumentId = null);
