using FamilyFinance.Application.Common;
using FluentValidation;

namespace FamilyFinance.Application.Services;

internal static class ValidationHelper
{
    public static async Task ValidateAsync<T>(IValidator<T> validator, T instance, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid)
        {
            return;
        }

        var errors = result.Errors
            .GroupBy(x => x.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray());

        throw new ValidationAppException(errors);
    }
}
