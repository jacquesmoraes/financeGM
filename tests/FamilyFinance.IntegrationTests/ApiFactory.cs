using FamilyFinance.Application.Abstractions;
using FamilyFinance.Infrastructure.Import;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace FamilyFinance.IntegrationTests;

public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("familyfinance")
        .WithUsername("familyfinance")
        .WithPassword("familyfinance")
        .Build();

    private readonly string _fileRoot = Path.Combine(Path.GetTempPath(), "familyfinance-uploads", Guid.NewGuid().ToString("N"));
    private readonly string _backupRoot = Path.Combine(Path.GetTempPath(), "familyfinance-backups", Guid.NewGuid().ToString("N"));
    private readonly long? _maxBackupZipBytes;

    public ApiFactory()
    {
    }

    internal ApiFactory(long maxBackupZipBytes)
    {
        _maxBackupZipBytes = maxBackupZipBytes;
    }

    public string FileRoot => _fileRoot;

    public string BackupRoot => _backupRoot;

    public string CurrentDocumentsRoot => Path.Combine(_fileRoot, FileStorageLayout.CurrentFolder);

    public ControllableBackupFailureSimulator FailureSimulator { get; } = new();

    public string PostgresContainerId => _postgres.Id;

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
        if (_maxBackupZipBytes is long maxBackupZipBytes)
        {
            builder.UseSetting("Backup:MaxBackupZipBytes", maxBackupZipBytes.ToString());
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBackupFailureSimulator>();
            services.AddSingleton<IBackupFailureSimulator>(FailureSimulator);
        });
    }

    public async Task ResetDatabaseAsync()
    {
        FailureSimulator.Reset();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyFinanceDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        ResetDirectory(_fileRoot);
        ResetDirectory(_backupRoot);
        Services.GetRequiredService<FileStorageLayout>().EnsureInitialized();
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

public sealed class BackupLimitApiFactory : ApiFactory
{
    public BackupLimitApiFactory() : base(20_000_000)
    {
    }
}

public sealed class BackupCreateLimitApiFactory : ApiFactory
{
    public BackupCreateLimitApiFactory() : base(4_096)
    {
    }
}
