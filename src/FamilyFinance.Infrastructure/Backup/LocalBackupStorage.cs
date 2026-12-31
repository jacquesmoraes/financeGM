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
    }

    public async Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken)
    {
        EnsureName(fileName);
        var path = Path.Combine(_root, fileName);
        await using var file = File.Create(path);
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await content.CopyToAsync(file, cancellationToken);
    }

    public IReadOnlyList<StoredBackupFile> List()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return Directory.GetFiles(_root, "familyfinance-*.zip")
            .Select(path => new FileInfo(path))
            .Where(info => BackupZipRules.IsBackupFileName(info.Name))
            .OrderByDescending(info => info.CreationTimeUtc)
            .Select(info => new StoredBackupFile(info.Name, info.Length, new DateTimeOffset(info.CreationTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    public Stream OpenRead(string fileName)
    {
        EnsureName(fileName);
        var path = Path.Combine(_root, fileName);
        if (!File.Exists(path))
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

    private static void EnsureName(string fileName)
    {
        if (!BackupZipRules.IsBackupFileName(fileName))
        {
            throw new InvalidOperationException("Nome de backup inválido.");
        }
    }
}
