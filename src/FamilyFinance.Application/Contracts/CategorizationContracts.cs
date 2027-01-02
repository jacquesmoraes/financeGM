using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record CategoryDto(
    Guid Id,
    Guid? ParentId,
    string Name,
    string DisplayName,
    bool IsActive,
    bool CanDelete = true);

public sealed record UpsertCategoryRequest(string Name, Guid? ParentId, bool IsActive = true);

public sealed record CategorizationRuleDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Pattern,
    RuleMatchType MatchType,
    int Priority,
    bool IsActive,
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId,
    TransactionKind? KindOverride);

public sealed record UpsertCategorizationRuleRequest(
    Guid CategoryId,
    string Pattern,
    RuleMatchType MatchType,
    int Priority,
    bool IsActive = true,
    Guid? InstitutionId = null,
    Guid? AccountId = null,
    Guid? CreditCardId = null,
    TransactionKind? KindOverride = null);

public sealed record AssignCategoryRequest(Guid CategoryId, bool CreateRule = false, bool ApplyToSimilar = false);

public sealed record SimilarTransactionsDto(int OpenCount, int ClosedCount);

public sealed record ExpenseLabelDto(Guid Id, string Name, string Description, bool CanDelete = true);

public sealed record UpsertExpenseLabelRequest(string Name, string Description);

public sealed record AssignTransactionLabelsRequest(IReadOnlyList<Guid> LabelIds, bool ApplyToSimilar = false);

public sealed record AssignKindRequest(TransactionKind Kind);

public sealed record ApplyRuleRequest(bool ApplyRetroactively);

public sealed record ReconciliationDto(
    Guid Id,
    ReconciliationKind Kind,
    ReconciliationStatus Status,
    decimal Confidence,
    Guid LeftTransactionId,
    string LeftDescription,
    DateOnly LeftDate,
    decimal LeftAmount,
    Guid RightTransactionId,
    string RightDescription,
    DateOnly RightDate,
    decimal RightAmount,
    decimal Amount,
    string? LeftAccountName,
    string? LeftCardName,
    string? LeftInstitutionName,
    string? RightAccountName,
    string? RightCardName,
    string? RightInstitutionName,
    IReadOnlyList<ExpenseLabelDto>? LeftLabels = null,
    IReadOnlyList<ExpenseLabelDto>? RightLabels = null);

public sealed record TransactionTraceDto(
    Guid TransactionId,
    Guid? ImportBatchId,
    Guid? ImportedDocumentId,
    Guid? ImportRecordId,
    string? OriginalFileName,
    string? ParserId,
    Guid? CategoryId,
    string? CategoryName,
    CategorizationSource CategorizationSource,
    decimal? CategoryConfidence);
