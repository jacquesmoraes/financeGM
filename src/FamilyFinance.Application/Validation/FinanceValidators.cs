using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using FluentValidation;

namespace FamilyFinance.Application.Validation;

public sealed class UpsertCategoryRequestValidator : AbstractValidator<UpsertCategoryRequest>
{
    public UpsertCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
    }
}

public sealed class UpsertCategorizationRuleRequestValidator : AbstractValidator<UpsertCategorizationRuleRequest>
{
    public UpsertCategorizationRuleRequestValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Pattern).NotEmpty().MaximumLength(240);
        RuleFor(x => x.MatchType).IsInEnum();
        RuleFor(x => x.Priority).InclusiveBetween(0, 1000);
    }
}

public sealed class UpsertInstitutionRequestValidator : AbstractValidator<UpsertInstitutionRequest>
{
    public UpsertInstitutionRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Code).MaximumLength(32);
    }
}

public sealed class UpsertAccountRequestValidator : AbstractValidator<UpsertAccountRequest>
{
    public UpsertAccountRequestValidator()
    {
        RuleFor(x => x.InstitutionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Ownership).IsInEnum();
        RuleFor(x => x.OwnerUserId)
            .NotEmpty()
            .When(x => x.Ownership == AccountOwnership.Individual);
        RuleFor(x => x.OwnerUserId)
            .Empty()
            .When(x => x.Ownership == AccountOwnership.Joint);
    }
}

public sealed class UpsertCreditCardRequestValidator : AbstractValidator<UpsertCreditCardRequest>
{
    public UpsertCreditCardRequestValidator()
    {
        RuleFor(x => x.InstitutionId).NotEmpty();
        RuleFor(x => x.HolderUserId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.LastFourDigits)
            .Matches(@"^\d{4}$")
            .WithMessage("O final do cartão deve ter exatamente 4 dígitos.")
            .When(x => !string.IsNullOrWhiteSpace(x.LastFourDigits));
        RuleFor(x => x.CreditLimit).GreaterThan(0).When(x => x.CreditLimit.HasValue);
        RuleFor(x => x.ClosingDay).InclusiveBetween(1, 28).When(x => x.ClosingDay.HasValue);
        RuleFor(x => x.DueDay).InclusiveBetween(1, 28).When(x => x.DueDay.HasValue);
    }
}
