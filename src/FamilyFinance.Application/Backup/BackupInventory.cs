using System.Security.Cryptography;

namespace FamilyFinance.Application.Backup;

public static class BackupInventory
{
    public static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static IReadOnlyList<BackupFileDigest> ListFiles(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => new BackupFileDigest(
                Path.GetRelativePath(root, path).Replace('\\', '/'),
                HashFile(path),
                new FileInfo(path).Length))
            .OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

public sealed record BackupFileDigest(string Path, string Sha256, long SizeBytes);
