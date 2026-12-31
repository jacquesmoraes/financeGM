using FamilyFinance.Application.Backup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Import;

public sealed class FileStorageLayout
{
    public const string CurrentFolder = "current";
    public const string IncomingPrefix = "incoming-";
    public const string PreviousPrefix = "previous-";
    public const string LayoutFileName = "layout.json";

    private readonly object _sync = new();
    private readonly string _volumeRoot;
    private bool _initialized;

    public FileStorageLayout(IOptions<FileStorageOptions> options, IWebHostEnvironment environment)
    {
        var configured = options.Value.Root;
        _volumeRoot = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
    }

    public string VolumeRoot => _volumeRoot;

    public string CurrentRoot => Path.Combine(_volumeRoot, CurrentFolder);

    public void EnsureInitialized()
    {
        lock (_sync)
        {
            Directory.CreateDirectory(_volumeRoot);
            if (!_initialized)
            {
                RecoverInterruptedSwap();
                MigrateLegacyLayout();
                WriteLayoutMarker();
                _initialized = true;
            }
            else if (!Directory.Exists(CurrentRoot))
            {
                RecoverInterruptedSwap();
            }

            Directory.CreateDirectory(CurrentRoot);
        }
    }

    public string CreateIncomingDirectory()
    {
        EnsureInitialized();
        var path = Path.Combine(_volumeRoot, IncomingPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public string CreatePreviousDirectory()
    {
        EnsureInitialized();
        return Path.Combine(_volumeRoot, PreviousPrefix + Guid.NewGuid().ToString("N"));
    }

    private void RecoverInterruptedSwap()
    {
        if (Directory.Exists(CurrentRoot))
        {
            DeleteMatchingDirectories(IncomingPrefix);
            return;
        }

        var previous = Directory.Exists(_volumeRoot)
            ? Directory.GetDirectories(_volumeRoot, PreviousPrefix + "*")
                .OrderByDescending(path => Directory.GetLastWriteTimeUtc(path))
                .FirstOrDefault()
            : null;
        if (previous is not null)
        {
            Directory.Move(previous, CurrentRoot);
        }

        DeleteMatchingDirectories(IncomingPrefix);
    }

    private void MigrateLegacyLayout()
    {
        if (!Directory.Exists(_volumeRoot))
        {
            return;
        }

        var legacyEntries = Directory.GetFileSystemEntries(_volumeRoot)
            .Where(path => !IsReservedName(Path.GetFileName(path)))
            .ToList();
        if (legacyEntries.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(CurrentRoot);
        foreach (var entry in legacyEntries)
        {
            CopyLegacyEntry(entry, CurrentRoot);
        }

        VerifyLegacyCopy(legacyEntries);
        foreach (var entry in legacyEntries)
        {
            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else if (File.Exists(entry))
            {
                File.Delete(entry);
            }
        }
    }

    private void CopyLegacyEntry(string source, string destinationRoot)
    {
        var name = Path.GetFileName(source);
        var destination = Path.Combine(destinationRoot, name);
        if (Directory.Exists(source))
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                CopyAndVerify(file, target);
            }

            return;
        }

        CopyAndVerify(source, destination);
    }

    private void VerifyLegacyCopy(IReadOnlyList<string> legacyEntries)
    {
        foreach (var entry in legacyEntries)
        {
            if (Directory.Exists(entry))
            {
                foreach (var file in Directory.EnumerateFiles(entry, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(_volumeRoot, file);
                    var copied = Path.Combine(CurrentRoot, relative);
                    EnsureSameHash(file, copied);
                }

                continue;
            }

            EnsureSameHash(entry, Path.Combine(CurrentRoot, Path.GetFileName(entry)));
        }
    }

    private static void CopyAndVerify(string source, string destination)
    {
        if (File.Exists(destination))
        {
            EnsureSameHash(source, destination);
            return;
        }

        File.Copy(source, destination, overwrite: false);
        EnsureSameHash(source, destination);
    }

    private static void EnsureSameHash(string source, string destination)
    {
        if (!File.Exists(destination)
            || !string.Equals(BackupInventory.HashFile(source), BackupInventory.HashFile(destination), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A migração dos documentos originais não conferiu os hashes.");
        }
    }

    private void WriteLayoutMarker()
    {
        var marker = Path.Combine(_volumeRoot, LayoutFileName);
        File.WriteAllText(marker, """{"version":1,"current":"current"}""");
    }

    private void DeleteMatchingDirectories(string prefix)
    {
        if (!Directory.Exists(_volumeRoot))
        {
            return;
        }

        foreach (var directory in Directory.GetDirectories(_volumeRoot, prefix + "*"))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    public static bool IsReservedName(string? name)
        => name is CurrentFolder or LayoutFileName
            || (name is not null && (name.StartsWith(IncomingPrefix, StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(PreviousPrefix, StringComparison.OrdinalIgnoreCase)));
}
