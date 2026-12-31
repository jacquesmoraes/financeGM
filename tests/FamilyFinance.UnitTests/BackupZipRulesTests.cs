using FamilyFinance.Application.Backup;

namespace FamilyFinance.UnitTests;

public sealed class BackupZipRulesTests
{
    [Fact]
    public void Backup_file_name_accepts_only_the_generated_pattern()
    {
        Assert.True(BackupZipRules.IsBackupFileName("familyfinance-20261231-153045.zip"));
        Assert.True(BackupZipRules.IsBackupFileName("familyfinance-20261231-153045-ab12cd34.zip"));
        Assert.False(BackupZipRules.IsBackupFileName("backup.zip"));
        Assert.False(BackupZipRules.IsBackupFileName("../familyfinance-20261231-153045.zip"));
        Assert.False(BackupZipRules.IsBackupFileName(".partial-ab12cd34"));
    }

    [Fact]
    public void Zip_entries_reject_path_traversal()
    {
        Assert.True(BackupZipRules.IsSafeEntryName("documents/workspace/file.csv"));
        Assert.True(BackupZipRules.IsSafeEntryName("manifest.json"));
        Assert.False(BackupZipRules.IsSafeEntryName("../secret.txt"));
        Assert.False(BackupZipRules.IsSafeEntryName("documents/../../secret.txt"));
        Assert.False(BackupZipRules.IsSafeEntryName("/tmp/secret.txt"));
        Assert.False(BackupZipRules.IsSafeEntryName("C:/secret.txt"));
    }

    [Fact]
    public void Backup_format_accepts_current_and_legacy_manifests()
    {
        Assert.True(BackupZipRules.IsSupportedFormat("familyfinance-backup-v2"));
        Assert.True(BackupZipRules.IsSupportedFormat("familyfinance-backup-v1"));
        Assert.False(BackupZipRules.IsSupportedFormat("other"));
    }

    [Fact]
    public void Inventory_hashes_extracted_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "familyfinance-inventory", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var file = Path.Combine(root, "doc.csv");
            File.WriteAllText(file, "data;valor\n");
            var items = BackupInventory.ListFiles(root);
            Assert.Single(items);
            Assert.Equal("doc.csv", items[0].Path);
            Assert.Equal(BackupInventory.HashFile(file), items[0].Sha256);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
