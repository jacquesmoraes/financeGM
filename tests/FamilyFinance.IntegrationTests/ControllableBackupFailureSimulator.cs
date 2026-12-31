using FamilyFinance.Application.Abstractions;

namespace FamilyFinance.IntegrationTests;

public sealed class ControllableBackupFailureSimulator : IBackupFailureSimulator
{
    public string? Mode { get; set; }

    public void AfterDatabaseRestore()
    {
        if (Has("after-database-restore"))
        {
            throw new InvalidOperationException("Falha simulada depois de restaurar o banco.");
        }
    }

    public void DuringRollback()
    {
        if (Has("during-rollback"))
        {
            throw new InvalidOperationException("Falha simulada durante o retorno ao estado anterior.");
        }
    }

    public void Reset() => Mode = null;

    private bool Has(string token)
        => !string.IsNullOrWhiteSpace(Mode)
            && Mode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains(token, StringComparer.OrdinalIgnoreCase);
}
