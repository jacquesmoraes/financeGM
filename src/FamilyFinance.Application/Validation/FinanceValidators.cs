using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Closing;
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

public sealed class UpsertExpenseLabelRequestValidator : AbstractValidator<UpsertExpenseLabelRequest>
{
    public UpsertExpenseLabelRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(280);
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
        RuleFor(x => x.KindOverride).IsInEnum().When(x => x.KindOverride is not null);
        RuleFor(x => x.KindOverride).Must(kind => kind != TransactionKind.Other)
            .When(x => x.KindOverride is not null)
            .WithMessage("A natureza da regra precisa ser definida.");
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
        RuleFor(x => x.ValidFromMonth)
            .Must(value => value is null || FinancialValidity.IsMonth(value))
            .WithMessage("Informe o início da vigência no formato AAAA-MM.");
        RuleFor(x => x.ValidToMonth)
            .Must(value => value is null || FinancialValidity.IsMonth(value))
            .WithMessage("Informe o fim da vigência no formato AAAA-MM.");
        RuleFor(x => x)
            .Must(x => x.ValidFromMonth is null || x.ValidToMonth is null || string.CompareOrdinal(x.ValidFromMonth, x.ValidToMonth) <= 0)
            .WithMessage("O início da vigência não pode ser posterior ao fim.");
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
        RuleFor(x => x.ValidFromMonth)
            .Must(value => value is null || FinancialValidity.IsMonth(value))
            .WithMessage("Informe o início da vigência no formato AAAA-MM.");
        RuleFor(x => x.ValidToMonth)
            .Must(value => value is null || FinancialValidity.IsMonth(value))
            .WithMessage("Informe o fim da vigência no formato AAAA-MM.");
        RuleFor(x => x)
            .Must(x => x.ValidFromMonth is null || x.ValidToMonth is null || string.CompareOrdinal(x.ValidFromMonth, x.ValidToMonth) <= 0)
            .WithMessage("O início da vigência não pode ser posterior ao fim.");
    }
}

public sealed class UpsertPatrimonialAssetRequestValidator : AbstractValidator<UpsertPatrimonialAssetRequest>
{
    public UpsertPatrimonialAssetRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).When(x => x.Amount.HasValue);
        RuleFor(x => x.Note).MaximumLength(240);
    }
}

public sealed class UpsertLiabilityRequestValidator : AbstractValidator<UpsertLiabilityRequest>
{
    public UpsertLiabilityRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).When(x => x.Amount.HasValue);
        RuleFor(x => x.Note).MaximumLength(240);
    }
}

public sealed class UpsertValuationRequestValidator : AbstractValidator<UpsertValuationRequest>
{
    public UpsertValuationRequestValidator()
    {
        RuleFor(x => x.ReferenceDate).Must(date => date != default).WithMessage("Informe a data da avaliação.");
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Note).MaximumLength(240);
    }
}

public sealed class UpsertGoalRequestValidator : AbstractValidator<UpsertGoalRequest>
{
    public UpsertGoalRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Metric).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Recurrence).IsInEnum();
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
        RuleFor(x => x.TargetAmount).GreaterThanOrEqualTo(0).When(x => x.TargetAmount.HasValue);
        RuleFor(x => x.Notes).MaximumLength(400);
    }
}

public sealed class UpsertGoalProgressRequestValidator : AbstractValidator<UpsertGoalProgressRequest>
{
    public UpsertGoalProgressRequestValidator()
    {
        RuleFor(x => x.ReferenceDate).Must(date => date != default).WithMessage("Informe a data do acompanhamento.");
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).When(x => x.Amount.HasValue);
        RuleFor(x => x.Note).MaximumLength(240);
    }
}
