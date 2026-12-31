using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record UpsertPatrimonialAssetRequest(
    string Name,
    PatrimonialAssetKind Kind,
    Guid? OwnerUserId,
    bool IsActive,
    decimal? Amount,
    DateOnly? ReferenceDate,
    string? Note);

public sealed record UpsertLiabilityRequest(
    string Name,
    LiabilityKind Kind,
    Guid? OwnerUserId,
    bool IsActive,
    decimal? Amount,
    DateOnly? ReferenceDate,
    string? Note);

public sealed record UpsertValuationRequest(
    DateOnly ReferenceDate,
    decimal Amount,
    string? Note);

public sealed record ValuationDto(
    Guid Id,
    DateOnly ReferenceDate,
    decimal Amount,
    string? Note);

public sealed record PatrimonialAssetDto(
    Guid Id,
    string Name,
    PatrimonialAssetKind Kind,
    Guid? OwnerUserId,
    string? OwnerName,
    bool IsActive,
    decimal? CurrentAmount,
    DateOnly? ValuationDate,
    IReadOnlyList<ValuationDto> Valuations);

public sealed record LiabilityDto(
    Guid Id,
    string Name,
    LiabilityKind Kind,
    Guid? OwnerUserId,
    string? OwnerName,
    bool IsActive,
    decimal? CurrentAmount,
    DateOnly? ValuationDate,
    IReadOnlyList<ValuationDto> Valuations);

public sealed record ReferencedItemDto(
    string Source,
    Guid? SourceId,
    string Name,
    decimal Amount,
    DateOnly? ReferenceDate,
    string Note);

public sealed record NetWorthEvolutionPointDto(
    DateOnly ReferenceDate,
    decimal Assets,
    decimal Liabilities,
    decimal NetWorth);

public sealed record NetWorthOverviewDto(
    DateOnly AsOf,
    bool HasData,
    bool IndicatorsPartial,
    decimal? TotalAssets,
    decimal? TotalLiabilities,
    decimal? NetWorth,
    decimal? BankCash,
    decimal? Investments,
    decimal ManualAssets,
    IReadOnlyList<ReferencedItemDto> ReferencedAssets,
    IReadOnlyList<PatrimonialAssetDto> Assets,
    IReadOnlyList<LiabilityDto> Liabilities,
    IReadOnlyList<NetWorthEvolutionPointDto> Evolution,
    IReadOnlyList<string> Notes);

public sealed record NetWorthReportSectionDto(
    bool Available,
    string Note,
    decimal? TotalAssets,
    decimal? TotalLiabilities,
    decimal? NetWorth,
    decimal? BankCash,
    decimal? Investments);
