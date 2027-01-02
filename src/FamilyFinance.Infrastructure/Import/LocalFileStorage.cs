using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public string Root { get; set; } = "uploads";
}

public sealed class LocalFileStorage : IFileStorage, IDocumentArchive
{
    private readonly FileStorageLayout _layout;
    private readonly IRestoreGate _restoreGate;

    public LocalFileStorage(FileStorageLayout layout, IRestoreGate restoreGate)
    {
        _layout = layout;
        _restoreGate = restoreGate;
        _layout.EnsureInitialized();
    }

    private string CurrentRoot => _layout.CurrentRoot;

    public async Task<string> SaveAsync(
        Guid workspaceId,
        Guid batchId,
        Guid documentId,
        string extension,
        Stream content,
        CancellationToken cancellationToken)
    {
        EnsureWritable();
        var relative = Path.Combine(workspaceId.ToString("N"), batchId.ToString("N"), documentId.ToString("N") + extension);
        var fullPath = Path.Combine(CurrentRoot, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await using var file = File.Create(fullPath);
        await content.CopyToAsync(file, cancellationToken);
        return relative.Replace('\\', '/');
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken)
    {
        var fullPath = Path.Combine(CurrentRoot, storagePath.Replace('/', Path.DirectorySeparatorChar));
        Stream stream = File.OpenRead(fullPath);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken)
    {
        EnsureWritable();
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(storagePath))
        {
            return Task.CompletedTask;
        }

        var fullPath = Path.Combine(CurrentRoot, storagePath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        var directory = Path.GetDirectoryName(fullPath);
        while (!string.IsNullOrWhiteSpace(directory)
            && directory.StartsWith(CurrentRoot, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(directory, CurrentRoot, StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(directory)
            && !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Directory.Delete(directory);
            directory = Path.GetDirectoryName(directory);
        }

        return Task.CompletedTask;
    }

    public Task CopyToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken)
        => SnapshotToDirectoryAsync(destinationDirectory, cancellationToken);

    public Task SnapshotToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        if (!Directory.Exists(CurrentRoot))
        {
            return Task.CompletedTask;
        }

        foreach (var file in Directory.EnumerateFiles(CurrentRoot, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(CurrentRoot, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }

        return Task.CompletedTask;
    }

    public Task ReplaceFromDirectoryAsync(string sourceDirectory, CancellationToken cancellationToken)
    {
        _layout.EnsureInitialized();
        var incoming = _layout.CreateIncomingDirectory();
        var previous = _layout.CreatePreviousDirectory();
        try
        {
            CopyDirectory(sourceDirectory, incoming, cancellationToken);
            EnsureCopiedHashes(sourceDirectory, incoming);

            if (Directory.Exists(CurrentRoot))
            {
                Directory.Move(CurrentRoot, previous);
            }

            Directory.Move(incoming, CurrentRoot);
            EnsureCopiedHashes(sourceDirectory, CurrentRoot);
            DeleteDirectory(previous);
            return Task.CompletedTask;
        }
        catch
        {
            if (!Directory.Exists(CurrentRoot) && Directory.Exists(previous))
            {
                Directory.Move(previous, CurrentRoot);
            }

            DeleteDirectory(incoming);
            throw;
        }
    }

    public IReadOnlyList<DocumentFileDigest> ListFiles()
        => BackupInventory.ListFiles(CurrentRoot)
            .Select(x => new DocumentFileDigest(x.Path, x.Sha256, x.SizeBytes))
            .ToList();

    public int CountFiles()
        => Directory.Exists(CurrentRoot)
            ? Directory.EnumerateFiles(CurrentRoot, "*", SearchOption.AllDirectories).Count()
            : 0;

    private void EnsureWritable()
    {
        if (_restoreGate.IsActive)
        {
            throw new ConflictException("A restauração está em andamento. Novas gravações de documentos ficam bloqueadas.");
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private static void EnsureCopiedHashes(string sourceDirectory, string destinationDirectory)
    {
        var source = BackupInventory.ListFiles(sourceDirectory);
        var destination = BackupInventory.ListFiles(destinationDirectory);
        if (source.Count != destination.Count)
        {
            throw new InvalidOperationException("A troca de documentos não preservou o inventário.");
        }

        var byPath = destination.ToDictionary(x => x.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var item in source)
        {
            if (!byPath.TryGetValue(item.Path, out var copy)
                || !string.Equals(copy.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)
                || copy.SizeBytes != item.SizeBytes)
            {
                throw new InvalidOperationException("A troca de documentos não conferiu os hashes.");
            }
        }
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
