using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record UpsertGoalRequest(
    string Name,
    GoalKind Kind,
    GoalMetric Metric,
    GoalStatus Status,
    GoalRecurrence Recurrence,
    int Year,
    decimal? TargetAmount,
    DateOnly? TargetDate,
    Guid? LinkedAssetId,
    Guid? LinkedLiabilityId,
    bool TargetConfirmed,
    string? Notes,
    bool IsActive);

public sealed record UpsertGoalProgressRequest(
    DateOnly ReferenceDate,
    decimal? Amount,
    bool Completed,
    string? Note);

public sealed record GoalProgressDto(
    Guid Id,
    DateOnly ReferenceDate,
    decimal? Amount,
    bool Completed,
    string? Note);

public sealed record GoalDto(
    Guid Id,
    string Name,
    GoalKind Kind,
    GoalMetric Metric,
    GoalStatus Status,
    GoalRecurrence Recurrence,
    int Year,
    decimal? TargetAmount,
    DateOnly? TargetDate,
    Guid? LinkedAssetId,
    string? LinkedAssetName,
    Guid? LinkedLiabilityId,
    string? LinkedLiabilityName,
    bool TargetConfirmed,
    string? Notes,
    bool IsActive,
    bool Automatic,
    bool HasSufficientData,
    decimal? CurrentAmount,
    decimal? ProgressPercent,
    bool Met,
    GoalTrackingState TrackingState,
    string ProgressNote,
    IReadOnlyList<GoalProgressDto> ProgressEntries);

public sealed record GoalOverviewDto(
    int Year,
    int Month,
    bool HasGoals,
    int ActiveCount,
    int CompletedCount,
    int AutomaticCount,
    IReadOnlyList<GoalDto> Goals,
    IReadOnlyList<string> Notes);

public sealed record GoalsReportSectionDto(
    bool Available,
    string Note,
    int ActiveCount,
    int CompletedCount,
    IReadOnlyList<GoalDto> Goals);
