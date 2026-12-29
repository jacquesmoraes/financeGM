using FamilyFinance.Application.Services;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<SetupService>();
        services.AddScoped<AuthService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<MemberService>();
        services.AddScoped<InstitutionService>();
        services.AddScoped<AccountService>();
        services.AddScoped<CreditCardService>();
        services.AddScoped<ImportService>();
        services.AddScoped<TransactionService>();
        services.AddScoped<CategorizationService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<ReconciliationService>();
        return services;
    }
}
