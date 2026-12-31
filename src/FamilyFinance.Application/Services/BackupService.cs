using System.IO.Compression;
using System.Text.Json;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Backup;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int RetainCount = 10;
    private const long MaxRestoreBytes = 200_000_000;

    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IAppDbContext _db;
    private readonly IDatabaseBackup _databaseBackup;
    private readonly IDocumentArchive _documents;
    private readonly IBackupStorage _storage;

    public BackupService(
        ICurrentUser currentUser,
        IAuditService audit,
        IAppDbContext db,
        IDatabaseBackup databaseBackup,
        IDocumentArchive documents,
        IBackupStorage storage)
    {
        _currentUser = currentUser;
        _audit = audit;
        _db = db;
        _databaseBackup = databaseBackup;
        _documents = documents;
        _storage = storage;
    }

    public async Task<IReadOnlyList<BackupDto>> ListAsync(CancellationToken cancellationToken)
    {
        await EnsureInstallationBackupAdminAsync(cancellationToken);
        var items = _storage.List().Select(ToDto).ToList();
        return items;
    }

    public async Task<BackupDto> CreateAsync(CancellationToken cancellationToken)
    {
        await EnsureInstallationBackupAdminAsync(cancellationToken);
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
            await _databaseBackup.VerifyDumpAsync(dumpPath, cancellationToken);
            await _documents.CopyToDirectoryAsync(documentsPath, cancellationToken);
            var inventory = BackupInventory.ListFiles(documentsPath);
            await EnsureDocumentsMatchDatabaseAsync(inventory, cancellationToken);
            var manifest = new BackupManifest(
                BackupZipRules.Format,
                createdAt,
                "pg_custom",
                inventory.Count,
                inventory.Count == 0,
                BackupInventory.HashFile(dumpPath),
                inventory.Select(x => new BackupInventoryItem(x.Path, x.Sha256, x.SizeBytes)).ToList());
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

    public async Task<(Stream Content, string FileName)> OpenDownloadAsync(string fileName, CancellationToken cancellationToken)
    {
        await EnsureInstallationBackupAdminAsync(cancellationToken);
        EnsureBackupFileName(fileName);
        try
        {
            return (_storage.OpenRead(fileName), fileName);
        }
        catch (FileNotFoundException)
        {
            throw new NotFoundException("Backup não encontrado.");
        }
    }

    public async Task DeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        await EnsureInstallationBackupAdminAsync(cancellationToken);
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
        await EnsureInstallationBackupAdminAsync(cancellationToken);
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

            var extracted = ExtractAndValidate(zipPath, work);
            await ValidateIsolatedAsync(extracted, cancellationToken);
            await SwapWithRollbackAsync(extracted, work, cancellationToken);
            await _audit.WriteAsync("backup.restored", "Backup", null, cancellationToken);
        }
        finally
        {
            DeleteDirectory(work);
        }
    }

    private async Task ValidateIsolatedAsync(ExtractedBackup extracted, CancellationToken cancellationToken)
    {
        await _databaseBackup.VerifyDumpAsync(extracted.DumpPath, cancellationToken);
        ValidateManifestFiles(extracted);

        var scratch = await _databaseBackup.CreateScratchDatabaseAsync(cancellationToken);
        try
        {
            await _databaseBackup.RestoreToDatabaseAsync(extracted.DumpPath, scratch, cancellationToken);
            var restoredDocuments = await _databaseBackup.ReadImportedDocumentsAsync(scratch, cancellationToken);
            MatchDocuments(restoredDocuments, extracted.Files, extracted.Manifest.DocumentCount);
        }
        finally
        {
            await _databaseBackup.DropDatabaseAsync(scratch, cancellationToken);
        }
    }

    private async Task SwapWithRollbackAsync(ExtractedBackup extracted, string work, CancellationToken cancellationToken)
    {
        var rollbackDump = Path.Combine(work, "rollback.dump");
        var rollbackDocuments = Path.Combine(work, "rollback-documents");
        await _databaseBackup.DumpAsync(rollbackDump, cancellationToken);
        await _documents.SnapshotToDirectoryAsync(rollbackDocuments, cancellationToken);

        var swapStarted = false;
        try
        {
            swapStarted = true;
            await _databaseBackup.RestoreAsync(extracted.DumpPath, cancellationToken);
            await _documents.ReplaceFromDirectoryAsync(extracted.DocumentsPath, cancellationToken);
            await EnsureDocumentsMatchDatabaseAsync(_documents.ListFiles().Select(x => new BackupFileDigest(x.Path, x.Sha256, x.SizeBytes)).ToList(), cancellationToken);
        }
        catch (Exception)
        {
            if (swapStarted)
            {
                try
                {
                    await _databaseBackup.RestoreAsync(rollbackDump, CancellationToken.None);
                    await _documents.ReplaceFromDirectoryAsync(rollbackDocuments, CancellationToken.None);
                }
                catch (Exception)
                {
                    throw new ValidationAppException(new Dictionary<string, string[]>
                    {
                        ["file"] = ["A restauração falhou e não foi possível recuperar o estado anterior."]
                    });
                }
            }

            throw;
        }
    }

    private static ExtractedBackup ExtractAndValidate(string zipPath, string work)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
            {
                if (!BackupZipRules.IsSafeEntryName(entry.FullName.TrimEnd('/')))
                {
                    throw InvalidBackup("O arquivo de backup contém um caminho inválido.");
                }

                continue;
            }

            if (!BackupZipRules.IsSafeEntryName(entry.FullName))
            {
                throw InvalidBackup("O arquivo de backup contém um caminho inválido.");
            }

            var destination = BackupZipRules.SafeExtractPath(work, entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }

        var manifestPath = Path.Combine(work, BackupZipRules.ManifestEntry);
        var dumpPath = Path.Combine(work, BackupZipRules.DatabaseEntry);
        if (!File.Exists(manifestPath) || !File.Exists(dumpPath))
        {
            throw InvalidBackup("O arquivo de backup está incompleto.");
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

        if (manifest is null || !BackupZipRules.IsSupportedFormat(manifest.Format) || manifest.DatabaseFormat != "pg_custom")
        {
            throw InvalidBackup("O arquivo de backup não é reconhecido por esta versão do sistema.");
        }

        var documentsPath = Path.Combine(work, "documents");
        return new ExtractedBackup(manifest, dumpPath, documentsPath, BackupInventory.ListFiles(documentsPath));
    }

    private static void ValidateManifestFiles(ExtractedBackup extracted)
    {
        var files = extracted.Files;
        if (!string.IsNullOrWhiteSpace(extracted.Manifest.DumpSha256)
            && !string.Equals(extracted.Manifest.DumpSha256, BackupInventory.HashFile(extracted.DumpPath), StringComparison.OrdinalIgnoreCase))
        {
            throw InvalidBackup("O dump do backup não confere com o manifesto.");
        }

        if (extracted.Manifest.Documents is { Count: > 0 } inventory)
        {
            if (inventory.Count != files.Count)
            {
                throw InvalidBackup("O inventário de documentos do backup está incompleto.");
            }

            var byPath = files.ToDictionary(x => x.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var item in inventory)
            {
                var path = BackupZipRules.NormalizeRelativePath(item.Path);
                if (!byPath.TryGetValue(path, out var file)
                    || !string.Equals(file.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)
                    || file.SizeBytes != item.SizeBytes)
                {
                    throw InvalidBackup("O inventário de documentos do backup está incompleto.");
                }
            }
        }

        if (extracted.Manifest.DocumentCount != files.Count)
        {
            throw InvalidBackup("A quantidade de documentos do backup não confere com o manifesto.");
        }

        if (extracted.Manifest.DocumentsEmpty && files.Count != 0)
        {
            throw InvalidBackup("O backup declara ausência de documentos, mas contém arquivos.");
        }

        if (extracted.Manifest.Format == BackupZipRules.Format
            && extracted.Manifest.DocumentCount == 0
            && !extracted.Manifest.DocumentsEmpty)
        {
            throw InvalidBackup("O backup não distingue a ausência legítima de documentos de um pacote incompleto.");
        }
    }

    private static void MatchDocuments(
        IReadOnlyList<RestoredDocumentRef> restoredDocuments,
        IReadOnlyList<BackupFileDigest> files,
        int manifestCount)
    {
        if (restoredDocuments.Count == 0 && files.Count == 0 && manifestCount == 0)
        {
            return;
        }

        if (restoredDocuments.Count == 0 && files.Count == 0)
        {
            throw InvalidBackup("O backup está incompleto.");
        }

        var byPath = files.ToDictionary(
            x => BackupZipRules.NormalizeRelativePath(x.Path),
            StringComparer.OrdinalIgnoreCase);

        foreach (var document in restoredDocuments)
        {
            var path = BackupZipRules.NormalizeRelativePath(document.StoragePath);
            if (!BackupZipRules.IsSafeEntryName(path) || !byPath.TryGetValue(path, out var file))
            {
                throw InvalidBackup("O backup está incompleto: falta um documento original referenciado pelo banco.");
            }

            if (!string.Equals(file.Sha256, document.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidBackup("Um documento do backup não confere com o banco restaurado.");
            }
        }

        if (manifestCount != files.Count)
        {
            throw InvalidBackup("A quantidade de documentos do backup não confere com o manifesto.");
        }
    }

    private async Task EnsureDocumentsMatchDatabaseAsync(IReadOnlyList<BackupFileDigest> files, CancellationToken cancellationToken)
    {
        var restoredDocuments = await _db.ImportedDocuments
            .IgnoreQueryFilters()
            .Select(x => new RestoredDocumentRef(x.StoragePath, x.Sha256))
            .ToListAsync(cancellationToken);
        MatchDocuments(restoredDocuments, files, files.Count);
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

    private async Task EnsureInstallationBackupAdminAsync(CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        if (_currentUser.Role != WorkspaceRole.Owner)
        {
            throw new ForbiddenException("Somente o responsável pode gerenciar backups.");
        }

        var workspaceCount = await _db.Workspaces.IgnoreQueryFilters().CountAsync(cancellationToken);
        if (workspaceCount != 1)
        {
            throw new ForbiddenException(
                "O backup é da instalação inteira. Enquanto houver mais de um workspace, só um administrador da instalação poderá gerenciá-lo.");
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

    private static ValidationAppException InvalidBackup(string message)
        => new(new Dictionary<string, string[]>
        {
            ["file"] = [message]
        });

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

    private sealed record ExtractedBackup(
        BackupManifest Manifest,
        string DumpPath,
        string DocumentsPath,
        IReadOnlyList<BackupFileDigest> Files);
}
