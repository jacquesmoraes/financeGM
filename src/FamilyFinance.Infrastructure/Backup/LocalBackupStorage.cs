using System.IO.Compression;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class LocalBackupStorage : IBackupStorage
{
    private readonly string _root;

    public LocalBackupStorage(IOptions<BackupOptions> options, IWebHostEnvironment environment)
    {
        var configured = options.Value.Root;
        _root = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
        Directory.CreateDirectory(_root);
        DeletePartialFiles();
    }

    public async Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken)
    {
        EnsureName(fileName);
        Directory.CreateDirectory(_root);
        var destination = Path.Combine(_root, fileName);
        if (File.Exists(destination))
        {
            throw new InvalidOperationException("Já existe um backup com esse nome.");
        }

        var partialPath = Path.Combine(_root, ".partial-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var file = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (content.CanSeek)
                {
                    content.Position = 0;
                }

                await content.CopyToAsync(file, cancellationToken);
                await file.FlushAsync(cancellationToken);
            }

            if (!IsCompleteBackup(partialPath))
            {
                throw new InvalidOperationException("O backup gerado está incompleto.");
            }

            File.Move(partialPath, destination);
        }
        catch
        {
            TryDelete(partialPath);
            throw;
        }
    }

    public IReadOnlyList<StoredBackupFile> List()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return Directory.GetFiles(_root, "familyfinance-*.zip")
            .Select(path => new FileInfo(path))
            .Where(info => BackupZipRules.IsBackupFileName(info.Name) && IsCompleteBackup(info.FullName))
            .OrderByDescending(info => info.CreationTimeUtc)
            .Select(info => new StoredBackupFile(info.Name, info.Length, new DateTimeOffset(info.CreationTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    public Stream OpenRead(string fileName)
    {
        EnsureName(fileName);
        var path = Path.Combine(_root, fileName);
        if (!File.Exists(path) || !IsCompleteBackup(path))
        {
            throw new FileNotFoundException("Backup não encontrado.", path);
        }

        return File.OpenRead(path);
    }

    public void Delete(string fileName)
    {
        EnsureName(fileName);
        var path = Path.Combine(_root, fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Backup não encontrado.", path);
        }

        File.Delete(path);
    }

    public void RetainNewest(int keep)
    {
        var files = List();
        if (files.Count == 0)
        {
            return;
        }

        var retain = Math.Max(keep, 1);
        foreach (var extra in files.Skip(retain))
        {
            Delete(extra.FileName);
        }
    }

    private void DeletePartialFiles()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        foreach (var path in Directory.GetFiles(_root, ".partial-*"))
        {
            TryDelete(path);
        }
    }

    private static bool IsCompleteBackup(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0)
            {
                return false;
            }

            using var stream = File.OpenRead(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            return archive.GetEntry(BackupZipRules.ManifestEntry) is not null
                && archive.GetEntry(BackupZipRules.DatabaseEntry) is not null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    private static void EnsureName(string fileName)
    {
        if (!BackupZipRules.IsBackupFileName(fileName))
        {
            throw new InvalidOperationException("Nome de backup inválido.");
        }
    }
}
