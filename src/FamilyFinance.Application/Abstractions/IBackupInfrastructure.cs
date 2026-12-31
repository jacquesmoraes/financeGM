namespace FamilyFinance.Application.Abstractions;

public interface IDatabaseBackup
{
    Task DumpAsync(string destinationPath, CancellationToken cancellationToken);

    Task RestoreAsync(string dumpPath, CancellationToken cancellationToken);
}

public interface IDocumentArchive
{
    Task CopyToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken);

    Task ReplaceFromDirectoryAsync(string sourceDirectory, CancellationToken cancellationToken);

    int CountFiles();
}

public interface IBackupStorage
{
    Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken);

    IReadOnlyList<StoredBackupFile> List();

    Stream OpenRead(string fileName);

    void Delete(string fileName);

    void RetainNewest(int keep);
}

public sealed record StoredBackupFile(string FileName, long SizeBytes, DateTimeOffset CreatedAt);
