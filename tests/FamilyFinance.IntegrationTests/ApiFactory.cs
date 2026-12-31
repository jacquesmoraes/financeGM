using FamilyFinance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace FamilyFinance.IntegrationTests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("familyfinance")
        .WithUsername("familyfinance")
        .WithPassword("familyfinance")
        .Build();

    private readonly string _fileRoot = Path.Combine(Path.GetTempPath(), "familyfinance-uploads", Guid.NewGuid().ToString("N"));
    private readonly string _backupRoot = Path.Combine(Path.GetTempPath(), "familyfinance-backups", Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:Key", "TEST_ONLY_FamilyFinance_ChangeMe_32chars!");
        builder.UseSetting("Jwt:Issuer", "FamilyFinance");
        builder.UseSetting("Jwt:Audience", "FamilyFinance.Client");
        builder.UseSetting("FileStorage:Root", _fileRoot);
        builder.UseSetting("Backup:Root", _backupRoot);
        builder.UseSetting("Backup:DockerContainer", _postgres.Id);
    }

    public async Task ResetDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        ResetDirectory(_fileRoot);
        ResetDirectory(_backupRoot);
    }

    private static void ResetDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
    }
}
