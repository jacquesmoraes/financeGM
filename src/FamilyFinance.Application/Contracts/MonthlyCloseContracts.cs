using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record ExpectedDocumentDto(
    Guid InstitutionId,
    string InstitutionName,
    Guid? AccountId,
    Guid? CreditCardId,
    string TargetName,
    FinancialDocumentType DocumentType,
    bool Imported,
    Guid? ImportedDocumentId,
    Guid? ImportBatchId,
    string? CoverageNote,
    bool HasCoverageConfirmation = false);

public sealed record ConfirmCoverageRequest(
    Guid? AccountId,
    Guid? CreditCardId,
    FinancialDocumentType DocumentType,
    CoverageConfirmationKind Kind,
    string Reason,
    Guid? ImportedDocumentId = null);

public sealed record RevertCoverageRequest(
    Guid? AccountId,
    Guid? CreditCardId,
    FinancialDocumentType DocumentType);

public sealed record UnreconciledItemDto(
    Guid TransactionId,
    DateOnly TransactionDate,
    string Description,
    decimal Amount,
    TransactionKind Kind,
    string? OriginName,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record DataQualityDto(
    decimal CategorizedPercent,
    decimal DocumentCoveragePercent,
    int PendingReviewCount,
    int PendingDuplicateCount,
    int DivergenceCount,
    int UninterpretedDocumentCount,
    int UnreconciledCount,
    int TransactionCount,
    int CategorizedCount);

public sealed record MonthlyCloseDto(
    string CompetenceMonth,
    MonthlyCloseStatus Status,
    bool CanClose,
    string? BlockReason,
    DateTimeOffset? ClosedAt,
    Guid? ClosedByUserId,
    string? ClosedByDisplayName,
    IReadOnlyList<ExpectedDocumentDto> ExpectedDocuments,
    IReadOnlyList<string> PendingInstitutions,
    DataQualityDto Quality,
    IReadOnlyList<string> Notes,
    IReadOnlyList<UnreconciledItemDto> UnreconciledItems);
