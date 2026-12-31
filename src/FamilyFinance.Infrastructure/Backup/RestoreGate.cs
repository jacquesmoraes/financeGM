using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class RestoreGate : IRestoreGate
{
    private int _active;

    public bool IsActive => Volatile.Read(ref _active) == 1;

    public IDisposable Enter()
    {
        if (Interlocked.CompareExchange(ref _active, 1, 0) != 0)
        {
            throw new ConflictException("A restauração já está em andamento.");
        }

        return new Release(this);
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
