using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class RestoreGate : IRestoreGate
{
    private readonly string _lockPath;
    private int _active;

    public RestoreGate(IOptions<BackupOptions> options, IWebHostEnvironment environment)
    {
        var configured = options.Value.Root;
        var backupRoot = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
        Directory.CreateDirectory(backupRoot);
        _lockPath = Path.Combine(backupRoot, "restore.lock");
    }

    public bool RequiresManualRecovery => File.Exists(_lockPath);

    public bool IsActive => Volatile.Read(ref _active) == 1 || RequiresManualRecovery;

    public IDisposable Enter()
    {
        if (RequiresManualRecovery)
        {
            throw new ConflictException("A instalação aguarda recuperação manual depois de uma falha dupla de restauração.");
        }

        if (Interlocked.CompareExchange(ref _active, 1, 0) != 0)
        {
            throw new ConflictException("A restauração já está em andamento.");
        }

        return new Release(this);
    }

    public void RequireManualRecovery(string slot)
    {
        File.WriteAllText(_lockPath, slot);
    }

    private void Exit() => Interlocked.Exchange(ref _active, 0);

    private sealed class Release : IDisposable
    {
        private RestoreGate? _gate;

        public Release(RestoreGate gate)
        {
            _gate = gate;
        }

        public void Dispose()
        {
            _gate?.Exit();
            _gate = null;
        }
    }
}
