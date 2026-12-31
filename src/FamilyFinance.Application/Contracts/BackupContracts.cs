namespace FamilyFinance.Application.Contracts;

public sealed record BackupDto(
    string FileName,
    long SizeBytes,
    DateTimeOffset CreatedAt,
    int DocumentCount);

public sealed record BackupManifest(
    string Format,
    DateTimeOffset CreatedAt,
    string DatabaseFormat,
    int DocumentCount,
    bool DocumentsEmpty = false,
    string? DumpSha256 = null,
    IReadOnlyList<BackupInventoryItem>? Documents = null);

public sealed record BackupInventoryItem(string Path, string Sha256, long SizeBytes);
