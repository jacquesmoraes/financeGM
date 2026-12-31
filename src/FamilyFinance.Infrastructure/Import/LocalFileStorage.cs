using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using FamilyFinance.Application.Import;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Import;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public string Root { get; set; } = "uploads";
}

public sealed class LocalFileStorage : IFileStorage, IDocumentArchive
{
    private readonly string _root;

    public LocalFileStorage(IOptions<FileStorageOptions> options, IWebHostEnvironment environment)
    {
        var configured = options.Value.Root;
        _root = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(
        Guid workspaceId,
        Guid batchId,
        Guid documentId,
        string extension,
        Stream content,
        CancellationToken cancellationToken)
    {
        var relative = Path.Combine(workspaceId.ToString("N"), batchId.ToString("N"), documentId.ToString("N") + extension);
        var fullPath = Path.Combine(_root, relative);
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
        var fullPath = Path.Combine(_root, storagePath.Replace('/', Path.DirectorySeparatorChar));
        Stream stream = File.OpenRead(fullPath);
        return Task.FromResult(stream);
    }

    public Task CopyToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken)
        => SnapshotToDirectoryAsync(destinationDirectory, cancellationToken);

    public Task SnapshotToDirectoryAsync(string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        if (!Directory.Exists(_root))
        {
            return Task.CompletedTask;
        }

        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(_root, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }

        return Task.CompletedTask;
    }

    public Task ReplaceFromDirectoryAsync(string sourceDirectory, CancellationToken cancellationToken)
    {
        var incoming = _root + ".incoming-" + Guid.NewGuid().ToString("N");
        var previous = _root + ".previous-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(incoming);
            if (Directory.Exists(sourceDirectory))
            {
                foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relative = Path.GetRelativePath(sourceDirectory, file);
                    var destination = Path.Combine(incoming, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(file, destination, overwrite: true);
                }
            }

            if (Directory.Exists(_root))
            {
                Directory.Move(_root, previous);
            }

            Directory.Move(incoming, _root);
            DeleteDirectory(previous);
            return Task.CompletedTask;
        }
        catch
        {
            if (!Directory.Exists(_root) && Directory.Exists(previous))
            {
                Directory.Move(previous, _root);
            }

            DeleteDirectory(incoming);
            throw;
        }
    }

    public IReadOnlyList<DocumentFileDigest> ListFiles()
        => BackupInventory.ListFiles(_root)
            .Select(x => new DocumentFileDigest(x.Path, x.Sha256, x.SizeBytes))
            .ToList();

    public int CountFiles()
        => Directory.Exists(_root)
            ? Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Count()
            : 0;

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
