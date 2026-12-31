using System.IO.Compression;
using System.Text.Json;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Services;

public sealed class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int RetainCount = 10;
    private const long MaxRestoreBytes = 200_000_000;

    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IDatabaseBackup _databaseBackup;
    private readonly IDocumentArchive _documents;
    private readonly IBackupStorage _storage;

    public BackupService(
        ICurrentUser currentUser,
        IAuditService audit,
        IDatabaseBackup databaseBackup,
        IDocumentArchive documents,
        IBackupStorage storage)
    {
        _currentUser = currentUser;
        _audit = audit;
        _databaseBackup = databaseBackup;
        _documents = documents;
        _storage = storage;
    }

    public Task<IReadOnlyList<BackupDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureOwner();
        cancellationToken.ThrowIfCancellationRequested();
        var items = _storage.List().Select(ToDto).ToList();
        return Task.FromResult<IReadOnlyList<BackupDto>>(items);
    }

    public async Task<BackupDto> CreateAsync(CancellationToken cancellationToken)
    {
        EnsureOwner();
        var createdAt = DateTimeOffset.UtcNow;
        var fileName = $"familyfinance-{createdAt:yyyyMMdd}-{createdAt:HHmmss}.zip";
        var work = CreateWorkDirectory();
        try
        {
            var payload = Path.Combine(work, "payload");
            Directory.CreateDirectory(payload);
            var dumpPath = Path.Combine(payload, BackupZipRules.DatabaseEntry);
            var documentsPath = Path.Combine(payload, "documents");
            await _databaseBackup.DumpAsync(dumpPath, cancellationToken);
            await _documents.CopyToDirectoryAsync(documentsPath, cancellationToken);
            var documentCount = _documents.CountFiles();
            var manifest = new BackupManifest(BackupZipRules.Format, createdAt, "pg_custom", documentCount);
            await File.WriteAllTextAsync(
                Path.Combine(payload, BackupZipRules.ManifestEntry),
                JsonSerializer.Serialize(manifest, JsonOptions),
                cancellationToken);

            var zipPath = Path.Combine(work, fileName);
            ZipFile.CreateFromDirectory(payload, zipPath, CompressionLevel.SmallestSize, includeBaseDirectory: false);
            await using (var zip = File.OpenRead(zipPath))
            {
                await _storage.SaveAsync(fileName, zip, cancellationToken);
            }

            _storage.RetainNewest(RetainCount);
            await _audit.WriteAsync("backup.created", "Backup", null, cancellationToken);
            var stored = _storage.List().First(x => x.FileName == fileName);
            return ToDto(stored);
        }
        finally
        {
            DeleteDirectory(work);
        }
    }

    public Task<(Stream Content, string FileName)> OpenDownloadAsync(string fileName, CancellationToken cancellationToken)
    {
        EnsureOwner();
        cancellationToken.ThrowIfCancellationRequested();
        EnsureBackupFileName(fileName);
        try
        {
            return Task.FromResult((_storage.OpenRead(fileName), fileName));
        }
        catch (FileNotFoundException)
        {
            throw new NotFoundException("Backup não encontrado.");
        }
    }

    public async Task DeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        EnsureOwner();
        cancellationToken.ThrowIfCancellationRequested();
        EnsureBackupFileName(fileName);
        try
        {
            _storage.Delete(fileName);
        }
        catch (FileNotFoundException)
        {
            throw new NotFoundException("Backup não encontrado.");
        }

        await _audit.WriteAsync("backup.deleted", "Backup", null, cancellationToken);
    }

    public async Task RestoreAsync(Stream zipContent, long length, bool confirm, CancellationToken cancellationToken)
    {
        EnsureOwner();
        if (!confirm)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["confirm"] = ["Confirme a restauração. Os dados atuais serão substituídos."]
            });
        }

        if (length <= 0 || length > MaxRestoreBytes)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["file"] = ["Envie um arquivo de backup de até 200 MB."]
            });
        }

        var work = CreateWorkDirectory();
        var zipPath = Path.Combine(work, "restore.zip");
        try
        {
            await using (var file = File.Create(zipPath))
            {
                await zipContent.CopyToAsync(file, cancellationToken);
            }

            ExtractAndValidate(zipPath, work);
            var dumpPath = Path.Combine(work, BackupZipRules.DatabaseEntry);
            var documentsPath = Path.Combine(work, "documents");
            await _databaseBackup.RestoreAsync(dumpPath, cancellationToken);
            await _documents.ReplaceFromDirectoryAsync(documentsPath, cancellationToken);
            await _audit.WriteAsync("backup.restored", "Backup", null, cancellationToken);
        }
        finally
        {
            DeleteDirectory(work);
        }
    }

    private static void ExtractAndValidate(string zipPath, string work)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
            {
                if (!BackupZipRules.IsSafeEntryName(entry.FullName.TrimEnd('/')))
                {
                    throw new ValidationAppException(new Dictionary<string, string[]>
                    {
                        ["file"] = ["O arquivo de backup contém um caminho inválido."]
                    });
                }

                continue;
            }

            if (!BackupZipRules.IsSafeEntryName(entry.FullName))
            {
                throw new ValidationAppException(new Dictionary<string, string[]>
                {
                    ["file"] = ["O arquivo de backup contém um caminho inválido."]
                });
            }

            var destination = BackupZipRules.SafeExtractPath(work, entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }

        var manifestPath = Path.Combine(work, BackupZipRules.ManifestEntry);
        var dumpPath = Path.Combine(work, BackupZipRules.DatabaseEntry);
        if (!File.Exists(manifestPath) || !File.Exists(dumpPath))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["file"] = ["O arquivo de backup está incompleto."]
            });
        }

        BackupManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
        }
        catch (JsonException)
        {
            manifest = null;
        }

        if (manifest is null || manifest.Format != BackupZipRules.Format || manifest.DatabaseFormat != "pg_custom")
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["file"] = ["O arquivo de backup não é reconhecido por esta versão do sistema."]
            });
        }
    }

    private BackupDto ToDto(StoredBackupFile file)
    {
        var documentCount = 0;
        try
        {
            using var stream = _storage.OpenRead(file.FileName);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            var manifestEntry = archive.GetEntry(BackupZipRules.ManifestEntry);
            if (manifestEntry is not null)
            {
                using var manifestStream = manifestEntry.Open();
                var manifest = JsonSerializer.Deserialize<BackupManifest>(manifestStream, JsonOptions);
                documentCount = manifest?.DocumentCount ?? 0;
            }
        }
        catch (InvalidDataException)
        {
            documentCount = 0;
        }

        return new BackupDto(file.FileName, file.SizeBytes, file.CreatedAt, documentCount);
    }

    private void EnsureOwner()
    {
        if (!_currentUser.IsAuthenticated || _currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        if (_currentUser.Role != WorkspaceRole.Owner)
        {
            throw new ForbiddenException("Somente o responsável pode gerenciar backups.");
        }
    }

    private static void EnsureBackupFileName(string fileName)
    {
        if (!BackupZipRules.IsBackupFileName(fileName))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["fileName"] = ["Nome de backup inválido."]
            });
        }
    }

    private static string CreateWorkDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "familyfinance-backup-work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }
}
