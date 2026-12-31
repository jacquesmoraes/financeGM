using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class BackupRuntime : IBackupRuntime
{
    private readonly BackupOptions _options;

    public BackupRuntime(IOptions<BackupOptions> options)
    {
        _options = options.Value;
    }

    public long MaxBackupZipBytes
        => _options.MaxBackupZipBytes > 0 ? _options.MaxBackupZipBytes : BackupLimits.MaxBackupZipBytes;

    public long MaxRestoreRequestBytes
        => MaxBackupZipBytes + (_options.MultipartEnvelopeMarginBytes > 0
            ? _options.MultipartEnvelopeMarginBytes
            : BackupLimits.MultipartEnvelopeMarginBytes);

    public int RetainCount => BackupLimits.RetainCount;
}

public sealed class DevelopmentBackupFailureSimulator : IBackupFailureSimulator
{
    private readonly BackupOptions _options;
    private readonly IHostEnvironment _environment;

    public DevelopmentBackupFailureSimulator(IOptions<BackupOptions> options, IHostEnvironment environment)
    {
        _options = options.Value;
        _environment = environment;
    }

    public void AfterDatabaseRestore()
    {
        if (ShouldFail("after-database-restore"))
        {
            throw new InvalidOperationException("Falha simulada depois de restaurar o banco.");
        }
    }

    public void DuringRollback()
    {
        if (ShouldFail("during-rollback"))
        {
            throw new InvalidOperationException("Falha simulada durante o retorno ao estado anterior.");
        }
    }

    private bool ShouldFail(string token)
        => _environment.IsDevelopment()
            && !string.IsNullOrWhiteSpace(_options.SimulateFailure)
            && _options.SimulateFailure.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains(token, StringComparer.OrdinalIgnoreCase);
}
