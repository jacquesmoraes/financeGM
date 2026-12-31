using System.Text;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Import;
using FamilyFinance.Infrastructure.Auditing;
using FamilyFinance.Infrastructure.Auth;
using FamilyFinance.Infrastructure.Backup;
using FamilyFinance.Infrastructure.Identity;
using FamilyFinance.Infrastructure.Import;
using FamilyFinance.Infrastructure.Persistence;
using FamilyFinance.Infrastructure.Reporting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyFinance.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.SectionName));

        services.AddDbContext<FamilyFinanceDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Default")));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<FamilyFinanceDbContext>());
        services.AddScoped<IWorkspaceContext, WorkspaceContext>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddSingleton<FileStorageLayout>();
        services.AddSingleton<IRestoreGate, RestoreGate>();
        services.AddSingleton<IBackupRuntime, BackupRuntime>();
        services.AddSingleton<IEmergencyRecoveryStore, EmergencyRecoveryStore>();
        services.AddSingleton<IBackupFailureSimulator, DevelopmentBackupFailureSimulator>();
        services.AddScoped<LocalFileStorage>();
        services.AddScoped<IFileStorage>(sp => sp.GetRequiredService<LocalFileStorage>());
        services.AddScoped<IDocumentArchive>(sp => sp.GetRequiredService<LocalFileStorage>());
        services.AddScoped<IBackupStorage, LocalBackupStorage>();
        services.AddScoped<IDatabaseBackup, PostgresCliBackup>();
        services.AddScoped<IReportPdfRenderer, QuestPdfReportRenderer>();
        services.AddScoped<IDocumentFormatDetector, DocumentFormatDetector>();
        services.AddScoped<IPdfTextExtractor, PdfPigTextExtractor>();
        services.AddScoped<ISpreadsheetTextExtractor, ClosedXmlSpreadsheetTextExtractor>();
        services.AddScoped<IDocumentParser, GenericOfxParser>();
        services.AddScoped<IDocumentParser, GenericCsvParser>();
        services.AddScoped<IDocumentParser, GenericXlsxParser>();
        services.AddScoped<IDocumentParser, GenericPdfParser>();
        services.AddScoped<IDocumentParser, InterCheckingOfxParser>();
        services.AddScoped<IDocumentParser, InterCheckingCsvParser>();
        services.AddScoped<IDocumentParser, InterInvoiceCsvParser>();
        services.AddScoped<IDocumentParser, XpMovementsOfxParser>();
        services.AddScoped<IDocumentParser, XpMovementsCsvParser>();
        services.AddScoped<IDocumentParser, XpPositionXlsxParser>();
        services.AddScoped<IDocumentParser, BradescoAmexInvoicePdfParser>();
        services.AddScoped<FamilyFinance.Core.Categorization.ITransactionCategorizationProvider, NullTransactionCategorizationProvider>();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<FamilyFinanceDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }
}
