namespace FamilyFinance.Infrastructure.Backup;

public sealed class BackupOptions
{
    public const string SectionName = "Backup";

    public string Root { get; set; } = "backups";

    public string? DockerContainer { get; set; }

    public string? PgDumpPath { get; set; }

    public string? PgRestorePath { get; set; }

    public long MaxBackupZipBytes { get; set; }

    public long MultipartEnvelopeMarginBytes { get; set; }

    public string? SimulateFailure { get; set; }
}
