using FamilyFinance.Core.Enums;

namespace FamilyFinance.Application.Import;

public sealed record ParsedTransaction(
    string? ExternalId,
    DateOnly Date,
    DateOnly? PostedDate,
    string Description,
    decimal SignedAmount,
    string Currency,
    TransactionKind Kind,
    int? InstallmentNumber,
    int? InstallmentTotal,
    int? SourcePage,
    string? SourceType = null,
    string? AssetClass = null,
    decimal? Quantity = null,
    decimal? AppliedAmount = null,
    decimal? NetAmount = null,
    decimal? AllocationPercent = null,
    string? Note = null);

public sealed record RejectedParseLine(
    int LineNumber,
    string Content,
    string Reason,
    int? Page = null);

public sealed record DeclaredBalances(
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    DateOnly? ClosingBalanceDate,
    decimal? AvailableBalance,
    DateOnly? CoverageStartDate = null,
    DateOnly? CoverageEndDate = null);

public sealed record ParseResult(
    FinancialDocumentType DocumentType,
    string? InstitutionCode,
    string? AccountHint,
    IReadOnlyList<ParsedTransaction> Transactions,
    IReadOnlyList<string> Warnings,
    bool RequiresOcr,
    bool RequiresCsvMapping,
    IReadOnlyList<string>? CsvHeaders,
    string? ExtractedTextPreview,
    IReadOnlyList<RejectedParseLine>? RejectedLines = null,
    DeclaredBalances? Balances = null);

public sealed record DocumentDetection(
    DocumentFormat Format,
    bool LooksLikeText);

public sealed record ParserScore(
    IDocumentParser Parser,
    decimal Confidence);

public sealed record ParseRequest(
    Stream Content,
    string FileName,
    DocumentFormat Format,
    CsvColumnMapping? CsvMapping);

public sealed record CsvColumnMapping(
    string DateColumn,
    string DescriptionColumn,
    string? AmountColumn,
    string? DebitColumn,
    string? CreditColumn,
    string? ExternalIdColumn,
    string? BalanceColumn = null);

public sealed record PdfExtractionResult(
    string Text,
    int PageCount,
    bool RequiresOcr);

public interface IDocumentParser
{
    string ParserId { get; }
    string? InstitutionCode { get; }
    FinancialDocumentType DocumentType { get; }
    DocumentFormat Format { get; }
    string LayoutVersion { get; }

    decimal Score(string fileName, DocumentFormat format, string? sampleText);

    Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken);
}

public interface IDocumentFormatDetector
{
    DocumentDetection Detect(string fileName, ReadOnlySpan<byte> header);
}

public interface IPdfTextExtractor
{
    PdfExtractionResult Extract(Stream content);
}

public interface ISpreadsheetTextExtractor
{
    string? ExtractSample(Stream content);
}

public interface IFileStorage
{
    Task<string> SaveAsync(Guid workspaceId, Guid batchId, Guid documentId, string extension, Stream content, CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken);

    Task DeleteAsync(string storagePath, CancellationToken cancellationToken);
}
