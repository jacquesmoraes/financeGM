using System.Text;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Import;

public sealed class GenericXlsxParser : IDocumentParser
{
    private readonly GenericCsvParser _csv = new();

    public string ParserId => "generic-xlsx";
    public string? InstitutionCode => null;
    public FinancialDocumentType DocumentType => FinancialDocumentType.Unknown;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Xlsx;
    public string LayoutVersion => "generic-xlsx-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
        => format == FamilyFinance.Core.Enums.DocumentFormat.Xlsx ? 0.72m : 0m;

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        XlsxTable table;
        try
        {
            table = XlsxWorkbookReader.Read(request.Content);
        }
        catch (InvalidOperationException ex)
        {
            return new ParseResult(
                FinancialDocumentType.Unknown,
                null,
                null,
                [],
                [ex.Message],
                false,
                false,
                [],
                null);
        }

        if (table.Headers.Count == 0)
        {
            return new ParseResult(
                FinancialDocumentType.Unknown,
                null,
                null,
                [],
                table.Warnings.Count == 0 ? ["A planilha não possui cabeçalho legível."] : table.Warnings,
                false,
                true,
                table.Headers,
                table.Csv);
        }

        await using var csvStream = new MemoryStream(Encoding.UTF8.GetBytes(table.Csv));
        var parsed = await _csv.ParseAsync(
            new ParseRequest(csvStream, Path.ChangeExtension(request.FileName, ".csv"), FamilyFinance.Core.Enums.DocumentFormat.Csv, request.CsvMapping),
            cancellationToken);

        var warnings = table.Warnings
            .Concat(parsed.Warnings.Select(RewriteWarning))
            .Distinct()
            .ToList();

        return parsed with
        {
            Warnings = warnings,
            CsvHeaders = parsed.CsvHeaders ?? table.Headers,
            ExtractedTextPreview = table.Csv.Length > 4000 ? table.Csv[..4000] : table.Csv
        };
    }

    private static string RewriteWarning(string warning) =>
        warning
            .Replace("O CSV não possui cabeçalho legível.", "A planilha não possui cabeçalho legível.", StringComparison.Ordinal)
            .Replace("Não foi possível reconhecer as colunas.", "Não foi possível reconhecer as colunas da planilha.", StringComparison.Ordinal);
}
