namespace FamilyFinance.Application.Abstractions;

public interface IDatabaseBackup
{
    Task DumpAsync(string destinationPath, CancellationToken cancellationToken);

    Task RestoreAsync(string dumpPath, CancellationToken cancellationToken);

    Task VerifyDumpAsync(string dumpPath, CancellationToken cancellationToken);

    Task<string> CreateScratchDatabaseAsync(CancellationToken cancellationToken);

    Task RestoreToDatabaseAsync(string dumpPath, string databaseName, CancellationToken cancellationToken);

    Task<IReadOnlyList<RestoredDocumentRef>> ReadImportedDocumentsAsync(string databaseName, CancellationToken cancellationToken);

    Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken);
}

public sealed record RestoredDocumentRef(string StoragePath, string Sha256);

public interface IDocumentArchive
{
    Task CopyToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken);

    Task ReplaceFromDirectoryAsync(string sourceDirectory, CancellationToken cancellationToken);

    Task SnapshotToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken);

    IReadOnlyList<DocumentFileDigest> ListFiles();

    int CountFiles();
}

public sealed record DocumentFileDigest(string Path, string Sha256, long SizeBytes);

public interface IBackupStorage
{
    Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken);

    IReadOnlyList<StoredBackupFile> List();

    Stream OpenRead(string fileName);

    void Delete(string fileName);

    void RetainNewest(int keep);
}

public sealed record StoredBackupFile(string FileName, long SizeBytes, DateTimeOffset CreatedAt);
