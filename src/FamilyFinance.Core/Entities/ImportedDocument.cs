using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class ImportedDocument
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ImportBatchId { get; set; }
    public Guid? InstitutionId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DocumentFormat Format { get; set; }
    public FinancialDocumentType DocumentType { get; set; } = FinancialDocumentType.Unknown;
    public string? ParserId { get; set; }
    public string? LayoutVersion { get; set; }
    public decimal DetectionConfidence { get; set; }
    public bool RequiresManualSelection { get; set; }
    public bool RequiresOcr { get; set; }
    public bool RequiresCsvMapping { get; set; }
    public string? DetectedCsvHeaders { get; set; }
    public string? CsvMappingJson { get; set; }
    public string? ExtractedTextPreview { get; set; }
    public string? Notes { get; set; }
    public decimal? OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public DateOnly? ClosingBalanceDate { get; set; }
    public DateOnly? CoverageStartDate { get; set; }
    public DateOnly? CoverageEndDate { get; set; }
    public decimal? AvailableBalance { get; set; }
    public decimal? MovementNet { get; set; }
    public decimal? ExpectedClosingBalance { get; set; }
    public decimal? BalanceDivergence { get; set; }
    public BalanceValidationStatus BalanceValidationStatus { get; set; } = BalanceValidationStatus.NotProvided;
    public DateTimeOffset CreatedAt { get; set; }

    public ImportBatch ImportBatch { get; set; } = null!;
    public ICollection<ImportRecord> Records { get; set; } = new List<ImportRecord>();
}
