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
        services.AddScoped<InvoiceService>();
        services.AddScoped<ImportService>();
        services.AddScoped<TransactionService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<CategorizationService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<ExpenseLabelService>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<ContributionReviewService>();
        services.AddScoped<DocumentCoverageService>();
        services.AddScoped<MonthlyCloseService>();
        services.AddScoped<ReportService>();
        services.AddScoped<BudgetService>();
        services.AddScoped<InvestmentPortfolioService>();
        services.AddScoped<NetWorthService>();
        services.AddScoped<GoalService>();
        services.AddScoped<BackupService>();
        return services;
    }
}
