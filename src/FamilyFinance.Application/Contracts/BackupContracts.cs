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
    int DocumentCount);
