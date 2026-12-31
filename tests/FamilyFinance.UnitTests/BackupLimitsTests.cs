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
            File.WriteAllText(Path.Combine(root, "familyfinance-20261231-010101.zip"), "a");
            File.SetCreationTimeUtc(Path.Combine(root, "familyfinance-20261231-010101.zip"), DateTime.UtcNow.AddMinutes(-2));
            File.WriteAllText(Path.Combine(root, "familyfinance-20261231-020202.zip"), "b");
            File.SetCreationTimeUtc(Path.Combine(root, "familyfinance-20261231-020202.zip"), DateTime.UtcNow.AddMinutes(-1));

            var storage = new LocalBackupStorage(
                Options.Create(new BackupOptions { Root = root }),
                new StubHostEnvironment { ContentRootPath = root });
            storage.RetainNewest(0);

            var remaining = storage.List();
            Assert.Single(remaining);
            Assert.Equal("familyfinance-20261231-020202.zip", remaining[0].FileName);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
