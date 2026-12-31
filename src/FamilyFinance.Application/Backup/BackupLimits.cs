namespace FamilyFinance.Application.Backup;

public static class BackupLimits
{
    public const long MaxBackupZipBytes = 200_000_000;
    public const long MultipartEnvelopeMarginBytes = 1_048_576;
    public const long MaxRestoreRequestBytes = MaxBackupZipBytes + MultipartEnvelopeMarginBytes;
    public const int RetainCount = 10;

    public static long ResolveMaxBackupZipBytes(long configured)
        => configured > 0 ? configured : MaxBackupZipBytes;

    public static long ResolveMultipartEnvelopeMarginBytes(long configured)
        => configured > 0 ? configured : MultipartEnvelopeMarginBytes;

    public static long ResolveMaxRestoreRequestBytes(long configuredZipBytes, long configuredMarginBytes)
        => ResolveMaxBackupZipBytes(configuredZipBytes) + ResolveMultipartEnvelopeMarginBytes(configuredMarginBytes);
}
