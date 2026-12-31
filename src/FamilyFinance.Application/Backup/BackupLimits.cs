namespace FamilyFinance.Application.Backup;

public static class BackupLimits
{
    public const long MaxBackupZipBytes = 200_000_000;
    public const long MultipartEnvelopeMarginBytes = 1_048_576;
    public const long MaxRestoreRequestBytes = MaxBackupZipBytes + MultipartEnvelopeMarginBytes;
    public const int RetainCount = 10;
}
