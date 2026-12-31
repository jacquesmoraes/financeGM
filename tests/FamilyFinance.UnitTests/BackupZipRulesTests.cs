using FamilyFinance.Application.Backup;

namespace FamilyFinance.UnitTests;

public sealed class BackupZipRulesTests
{
    [Fact]
    public void Backup_file_name_accepts_only_the_generated_pattern()
    {
        Assert.True(BackupZipRules.IsBackupFileName("familyfinance-20261231-153045.zip"));
        Assert.False(BackupZipRules.IsBackupFileName("backup.zip"));
        Assert.False(BackupZipRules.IsBackupFileName("../familyfinance-20261231-153045.zip"));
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
}
