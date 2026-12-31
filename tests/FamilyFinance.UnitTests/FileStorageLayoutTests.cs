using FamilyFinance.Application.Backup;
using FamilyFinance.Infrastructure.Backup;
using FamilyFinance.Infrastructure.Import;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace FamilyFinance.UnitTests;

public sealed class FileStorageLayoutTests
{
    [Fact]
    public void Legacy_files_are_copied_into_current_and_hashes_match()
    {
        var root = CreateTempRoot();
        try
        {
            var legacy = Path.Combine(root, "workspace", "batch", "doc.csv");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, "data;valor\n1;10\n");
            var hash = BackupInventory.HashFile(legacy);

            var layout = CreateLayout(root);
            layout.EnsureInitialized();

            var migrated = Path.Combine(root, "current", "workspace", "batch", "doc.csv");
            Assert.True(File.Exists(migrated));
            Assert.Equal(hash, BackupInventory.HashFile(migrated));
            Assert.False(Directory.Exists(Path.Combine(root, "workspace")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Replace_swaps_subdirectories_without_renaming_the_volume_root()
    {
        var root = CreateTempRoot();
        try
        {
            var layout = CreateLayout(root);
            layout.EnsureInitialized();
            var storage = new LocalFileStorage(layout, CreateGate(root));
            var currentFile = Path.Combine(layout.CurrentRoot, "keep.csv");
            File.WriteAllText(currentFile, "old");

            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "keep.csv"), "new");

            await storage.ReplaceFromDirectoryAsync(source, CancellationToken.None);

            Assert.True(Directory.Exists(root));
            Assert.Equal("new", File.ReadAllText(Path.Combine(layout.CurrentRoot, "keep.csv")));
            Assert.Empty(Directory.GetDirectories(root, "incoming-*"));
            Assert.Empty(Directory.GetDirectories(root, "previous-*"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Interrupted_swap_recovers_previous_when_current_is_missing()
    {
        var root = CreateTempRoot();
        try
        {
            var previous = Path.Combine(root, "previous-abc");
            Directory.CreateDirectory(previous);
            File.WriteAllText(Path.Combine(previous, "doc.csv"), "recovered");

            var layout = CreateLayout(root);
            layout.EnsureInitialized();

            Assert.Equal("recovered", File.ReadAllText(Path.Combine(layout.CurrentRoot, "doc.csv")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static FileStorageLayout CreateLayout(string root)
        => new(
            Options.Create(new FileStorageOptions { Root = root }),
            new StubHostEnvironment { ContentRootPath = root });

    private static RestoreGate CreateGate(string root)
        => new(
            Options.Create(new BackupOptions { Root = Path.Combine(root, "backups") }),
            new StubHostEnvironment { ContentRootPath = root });

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "familyfinance-layout", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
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
