using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record ImportBatchSummaryDto(
    Guid Id,
    ImportBatchStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? ReversedAt,
    int DocumentCount,
    int RecordCount,
    int DuplicateCount,
    int InconsistencyCount,
    IReadOnlyList<string> FileNames);

public sealed record ImportPreviewDto(
    Guid Id,
    ImportBatchStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? ReversedAt,
    ImportPreviewSummaryDto Summary,
    IReadOnlyList<ImportedDocumentDto> Documents);

public sealed record ImportPreviewSummaryDto(
    int Found,
    int NewRecords,
    int Duplicates,
    int Categorized,
    int PendingReview,
    decimal IncomeTotal,
    decimal ExpenseTotal,
    decimal TransferTotal,
    int Inconsistencies,
    int PendingDestinations,
    decimal PendingTotal,
    decimal InvoicePaymentTotal);

public sealed record ImportedDocumentDto(
    Guid Id,
    string OriginalFileName,
    DocumentFormat Format,
    FinancialDocumentType DocumentType,
    string? ParserId,
    string? LayoutVersion,
    decimal DetectionConfidence,
    bool RequiresManualSelection,
    bool RequiresOcr,
    bool RequiresCsvMapping,
    IReadOnlyList<string> CsvHeaders,
    CsvColumnMappingDto? CsvMapping,
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId,
    string? ExtractedTextPreview,
    string? Notes,
    string Sha256,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    DateOnly? ClosingBalanceDate,
    DateOnly? CoverageStartDate,
    DateOnly? CoverageEndDate,
    decimal? AvailableBalance,
    decimal? MovementNet,
    decimal? ExpectedClosingBalance,
    decimal? BalanceDivergence,
    BalanceValidationStatus BalanceValidationStatus,
    IReadOnlyList<ImportRecordDto> Records);

public sealed record ImportRecordDto(
    Guid Id,
    Guid? AccountId,
    Guid? CreditCardId,
    string? ExternalId,
    DateOnly? TransactionDate,
    string CompetenceMonth,
    string OriginalDescription,
    decimal? Amount,
    string Currency,
    TransactionKind Kind,
    CashDirection Direction,
    ImportRecordStatus Status,
    string? Inconsistency,
    bool IncludeOnConfirm,
    string? OmitReason,
    DuplicateReviewDecision DuplicateReviewDecision,
    Guid? CategoryId,
    decimal? CategoryConfidence,
    CategorizationSource CategorizationSource,
    bool NeedsCategoryReview,
    Guid? MatchedManualTransactionId,
    ManualMatchDecision ManualMatchDecision,
    IReadOnlyList<ManualMatchCandidateDto> ManualMatchCandidates,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record ManualMatchCandidateDto(
    Guid Id,
    DateOnly TransactionDate,
    decimal Amount,
    string UserNote,
    string? CategoryName,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record UpdateImportManualMatchRequest(bool Accept, Guid? ManualTransactionId = null);

public sealed record CsvColumnMappingDto(
    string DateColumn,
    string DescriptionColumn,
    string? AmountColumn,
    string? DebitColumn,
    string? CreditColumn,
    string? ExternalIdColumn,
    string? BalanceColumn = null);

public sealed record SelectImportTargetRequest(
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId,
    FinancialDocumentType DocumentType,
    bool ConfirmInstitutionMismatch = false);

public sealed record UpdateImportRecordRequest(
    bool IncludeOnConfirm,
    bool AcknowledgeInvalid = false,
    string? OmitReason = null,
    decimal? Amount = null);

public sealed record TransactionDto(
    Guid Id,
    Guid? AccountId,
    string? AccountName,
    Guid? CreditCardId,
    string? CreditCardName,
    DateOnly TransactionDate,
    string CompetenceMonth,
    string OriginalDescription,
    decimal Amount,
    string Currency,
    TransactionKind Kind,
    CashDirection Direction,
    ReviewStatus ReviewStatus,
    Guid? ImportBatchId,
    Guid? CategoryId,
    string? CategoryName,
    CategorizationSource CategorizationSource,
    decimal? CategoryConfidence,
    Guid? ImportedDocumentId,
    string? OriginalFileName,
    TransactionKind OriginalKind,
    bool IsManual,
    string? UserNote,
    bool AwaitingStatement,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record CreateManualExpenseRequest(
    DateOnly TransactionDate,
    decimal Amount,
    Guid? AccountId,
    Guid? CreditCardId,
    string Description,
    Guid? CategoryId);

public sealed record TransactionFilter(
    DateOnly? From,
    DateOnly? To,
    Guid? AccountId,
    Guid? CreditCardId,
    TransactionKind? Kind,
    bool? PendingOnly = null,
    Guid? CategoryId = null,
    Guid? InstitutionId = null,
    Guid? HolderUserId = null,
    string? Search = null,
    string? CompetenceMonth = null,
    string? CashFlow = null,
    string? CompetenceFrom = null,
    string? CompetenceTo = null);
