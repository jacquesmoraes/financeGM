using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record CreditCardInvoiceDto(
    Guid Id,
    Guid CreditCardId,
    string CreditCardName,
    string CompetenceMonth,
    DateOnly? ClosingDate,
    DateOnly? DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    InvoiceStatus Status,
    IReadOnlyList<TransactionDto> Purchases,
    IReadOnlyList<TransactionDto> Refunds,
    IReadOnlyList<InvoicePaymentViewDto> Payments,
    decimal? DeclaredTotal,
    decimal CalculatedTotal,
    decimal OpenAmount,
    decimal? PreviousBalance,
    Guid? SourceDocumentId,
    IReadOnlyList<InvoicePaymentViewDto> UnallocatedPayments);

public sealed record InvoicePaymentViewDto(
    Guid Id,
    DateOnly TransactionDate,
    string OriginalDescription,
    decimal OriginalAmount,
    decimal AllocatedToInvoice,
    decimal UnallocatedRemainder,
    IReadOnlyList<ExpenseLabelDto>? Labels = null);

public sealed record CreditCardInvoiceSummaryDto(
    Guid Id,
    Guid CreditCardId,
    string CompetenceMonth,
    DateOnly? ClosingDate,
    DateOnly? DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    InvoiceStatus Status,
    decimal? DeclaredTotal,
    decimal OpenAmount);

public sealed record InstallmentProjectionDto(
    Guid PlanId,
    Guid CreditCardId,
    string CreditCardName,
    string Description,
    int Number,
    int TotalInstallments,
    string CompetenceMonth,
    decimal Amount,
    InstallmentStatus Status,
    bool NeedsReview);

public sealed record CardOverviewDto(
    CreditCardDto Card,
    CreditCardInvoiceSummaryDto? CurrentInvoice,
    IReadOnlyList<CreditCardInvoiceSummaryDto> PreviousInvoices,
    IReadOnlyList<InstallmentProjectionDto> FutureInstallments,
    decimal FutureCommitment,
    decimal? AvailableLimit,
    bool CurrentInvoiceMissing,
    bool AvailableLimitIsEstimate,
    decimal? ContractedLimit,
    decimal? DeclaredAvailableLimit,
    decimal? EstimatedUsedLimit,
    DateOnly ReferenceDate);
