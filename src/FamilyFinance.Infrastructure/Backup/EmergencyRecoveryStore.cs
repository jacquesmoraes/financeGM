using FamilyFinance.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class EmergencyRecoveryStore : IEmergencyRecoveryStore
{
    private readonly string _root;

    public EmergencyRecoveryStore(IOptions<BackupOptions> options, IWebHostEnvironment environment)
    {
        var configured = options.Value.Root;
        var backupRoot = Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
        _root = Path.Combine(backupRoot, "emergency");
        Directory.CreateDirectory(_root);
        RestrictDirectory(_root);
    }

    public string CreateSlot()
    {
        var slot = Guid.NewGuid().ToString("N");
        var path = SlotPath(slot);
        Directory.CreateDirectory(path);
        Directory.CreateDirectory(GetDocumentsPath(slot));
        RestrictDirectory(path);
        File.WriteAllText(StatusPath(slot), """{"state":"working"}""");
        return slot;
    }

    public string GetDumpPath(string slot) => Path.Combine(SlotPath(slot), "rollback.dump");

    public string GetDocumentsPath(string slot) => Path.Combine(SlotPath(slot), "documents");

    public void Preserve(string slot, string reason)
    {
        var path = SlotPath(slot);
        if (!Directory.Exists(path))
        {
            throw new InvalidOperationException("A cópia de emergência não foi encontrada.");
        }

        File.WriteAllText(StatusPath(slot), $$"""{"state":"preserved","reason":{{System.Text.Json.JsonSerializer.Serialize(reason)}}}""");
        RestrictDirectory(path);
    }

    public void Discard(string slot)
    {
        var path = SlotPath(slot);
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public IReadOnlyList<string> ListPreserved()
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        return Directory.GetDirectories(_root)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && File.Exists(Path.Combine(_root, name!, "status.json")))
            .Where(name => File.ReadAllText(Path.Combine(_root, name!, "status.json")).Contains("preserved", StringComparison.Ordinal))
            .Cast<string>()
            .ToList();
    }

    private string SlotPath(string slot)
    {
        if (slot.Length != 32 || slot.Any(ch => ch is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        {
            throw new InvalidOperationException("Identificador de recuperação inválido.");
        }

        return Path.Combine(_root, slot);
    }

    private string StatusPath(string slot) => Path.Combine(SlotPath(slot), "status.json");

    private static void RestrictDirectory(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
        }
    }
}
