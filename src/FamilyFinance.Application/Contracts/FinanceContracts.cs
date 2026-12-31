using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Contracts;

public sealed record InstitutionDto(Guid Id, string Name, string? Code, bool IsActive);

public sealed record UpsertInstitutionRequest(string Name, string? Code, bool IsActive = true);

public sealed record AccountDto(
    Guid Id,
    Guid InstitutionId,
    string InstitutionName,
    string Name,
    AccountKind Kind,
    AccountOwnership Ownership,
    Guid? OwnerUserId,
    string? OwnerDisplayName,
    string Currency,
    bool IsActive,
    string? ValidFromMonth,
    string? ValidToMonth);

public sealed record UpsertAccountRequest(
    Guid InstitutionId,
    string Name,
    AccountKind Kind,
    AccountOwnership Ownership,
    Guid? OwnerUserId,
    bool IsActive = true,
    string? ValidFromMonth = null,
    string? ValidToMonth = null);

public sealed record AccountFilter(
    Guid? OwnerUserId,
    AccountOwnership? Ownership,
    Guid? InstitutionId,
    AccountKind? Kind);

public sealed record CreditCardDto(
    Guid Id,
    Guid InstitutionId,
    string InstitutionName,
    Guid HolderUserId,
    string HolderDisplayName,
    string Name,
    string? LastFourDigits,
    decimal? CreditLimit,
    int? ClosingDay,
    int? DueDay,
    bool IsActive,
    string? ValidFromMonth,
    string? ValidToMonth);

public sealed record UpsertCreditCardRequest(
    Guid InstitutionId,
    Guid HolderUserId,
    string Name,
    string? LastFourDigits,
    decimal? CreditLimit,
    int? ClosingDay,
    int? DueDay,
    bool IsActive = true,
    string? ValidFromMonth = null,
    string? ValidToMonth = null);

public sealed record CreditCardFilter(Guid? HolderUserId, Guid? InstitutionId);
