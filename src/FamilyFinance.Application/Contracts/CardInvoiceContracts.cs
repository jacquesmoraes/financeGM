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
    IReadOnlyList<TransactionDto> Payments);

public sealed record CreditCardInvoiceSummaryDto(
    Guid Id,
    Guid CreditCardId,
    string CompetenceMonth,
    DateOnly? ClosingDate,
    DateOnly? DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    InvoiceStatus Status);

public sealed record InstallmentProjectionDto(
    Guid PlanId,
    Guid CreditCardId,
    string CreditCardName,
    string Description,
    int Number,
    int TotalInstallments,
    string CompetenceMonth,
    decimal Amount,
    InstallmentStatus Status);

public sealed record CardOverviewDto(
    CreditCardDto Card,
    CreditCardInvoiceSummaryDto? CurrentInvoice,
    IReadOnlyList<CreditCardInvoiceSummaryDto> PreviousInvoices,
    IReadOnlyList<InstallmentProjectionDto> FutureInstallments,
    decimal FutureCommitment,
    decimal? AvailableLimit);
