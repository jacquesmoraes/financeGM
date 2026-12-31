using System.Text.RegularExpressions;

namespace FamilyFinance.Application.Backup;

public static partial class BackupZipRules
{
    public const string Format = "familyfinance-backup-v2";
    public const string LegacyFormat = "familyfinance-backup-v1";
    public const string ManifestEntry = "manifest.json";
    public const string DatabaseEntry = "database.dump";
    public const string DocumentsPrefix = "documents/";

    public static bool IsSupportedFormat(string? format)
        => format is Format or LegacyFormat;

    public static bool IsBackupFileName(string? fileName)
        => !string.IsNullOrWhiteSpace(fileName) && BackupFileNameRegex().IsMatch(fileName);

    public static bool IsPartialBackupFileName(string? fileName)
        => !string.IsNullOrWhiteSpace(fileName)
            && fileName.StartsWith(".partial-", StringComparison.OrdinalIgnoreCase);

    public static bool IsSafeEntryName(string? entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName))
        {
            return false;
        }

        var normalized = entryName.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains(':') || Path.IsPathRooted(entryName))
        {
            return false;
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && parts.All(part => part is not "." and not "..");
    }

    public static string SafeExtractPath(string destinationRoot, string entryName)
    {
        if (!IsSafeEntryName(entryName))
        {
            throw new InvalidOperationException("O arquivo de backup contém um caminho inválido.");
        }

        var combined = Path.GetFullPath(Path.Combine(destinationRoot, entryName.Replace('/', Path.DirectorySeparatorChar)));
        var root = Path.GetFullPath(destinationRoot);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(combined, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("O arquivo de backup contém um caminho inválido.");
        }

        return combined;
    }

    public static string NormalizeRelativePath(string path)
        => path.Replace('\\', '/').TrimStart('/');

    [GeneratedRegex(@"^familyfinance-\d{8}-\d{6}(-[0-9a-f]{8})?\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex BackupFileNameRegex();
}
