using FamilyFinance.Application.Backup;
using FamilyFinance.Infrastructure.Backup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace FamilyFinance.UnitTests;

public sealed class BackupLimitsTests
{
    [Fact]
    public void Restore_request_limit_includes_multipart_margin()
    {
        Assert.Equal(BackupLimits.MaxBackupZipBytes + BackupLimits.MultipartEnvelopeMarginBytes, BackupLimits.MaxRestoreRequestBytes);
        Assert.True(BackupLimits.MaxRestoreRequestBytes > BackupLimits.MaxBackupZipBytes);
    }

    [Fact]
    public void Retention_keeps_the_newest_backup_when_keep_is_zero()
    {
        var root = Path.Combine(Path.GetTempPath(), "familyfinance-retain", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            WriteCompleteBackup(Path.Combine(root, "familyfinance-20261231-010101.zip"));
            File.SetCreationTimeUtc(Path.Combine(root, "familyfinance-20261231-010101.zip"), DateTime.UtcNow.AddMinutes(-2));
            WriteCompleteBackup(Path.Combine(root, "familyfinance-20261231-020202.zip"));
            File.SetCreationTimeUtc(Path.Combine(root, "familyfinance-20261231-020202.zip"), DateTime.UtcNow.AddMinutes(-1));
            File.WriteAllText(Path.Combine(root, "familyfinance-20261231-030303.zip"), "incomplete");
            File.SetCreationTimeUtc(Path.Combine(root, "familyfinance-20261231-030303.zip"), DateTime.UtcNow);

            var storage = new LocalBackupStorage(
                Options.Create(new BackupOptions { Root = root }),
                new StubHostEnvironment { ContentRootPath = root });
            storage.RetainNewest(0);

            var remaining = storage.List();
            Assert.Single(remaining);
            Assert.Equal("familyfinance-20261231-020202.zip", remaining[0].FileName);
            Assert.True(File.Exists(Path.Combine(root, "familyfinance-20261231-030303.zip")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Configured_limits_are_shared_by_create_and_restore()
    {
        Assert.Equal(20_000_000, BackupLimits.ResolveMaxBackupZipBytes(20_000_000));
        Assert.Equal(21_048_576, BackupLimits.ResolveMaxRestoreRequestBytes(20_000_000, 0));
        Assert.Equal(BackupLimits.MaxBackupZipBytes, BackupLimits.ResolveMaxBackupZipBytes(0));
    }

    private static void WriteCompleteBackup(string path)
    {
        using var stream = File.Create(path);
        using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create);
        archive.CreateEntry(BackupZipRules.ManifestEntry);
        archive.CreateEntry(BackupZipRules.DatabaseEntry);
    }

    private sealed class StubHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
