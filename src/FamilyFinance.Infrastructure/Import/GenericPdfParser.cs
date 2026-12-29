using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Import;

public sealed class GenericPdfParser : IDocumentParser
{
    private readonly IPdfTextExtractor _extractor;

    public GenericPdfParser(IPdfTextExtractor extractor)
    {
        _extractor = extractor;
    }

    public string ParserId => "generic-pdf-extract";
    public string? InstitutionCode => null;
    public FinancialDocumentType DocumentType => FinancialDocumentType.Unknown;
    public DocumentFormat Format => DocumentFormat.Pdf;
    public string LayoutVersion => "extract-only";

    public decimal Score(string fileName, DocumentFormat format, string? sampleText)
        => format == DocumentFormat.Pdf ? 0.4m : 0m;

    public Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        request.Content.Position = 0;
        var extraction = _extractor.Extract(request.Content);
        var preview = extraction.Text.Length > 1500 ? extraction.Text[..1500] : extraction.Text;
        var warnings = new List<string>();

        if (extraction.RequiresOcr)
        {
            warnings.Add("O PDF parece conter apenas imagens. É necessário OCR antes de extrair lançamentos.");
        }
        else
        {
            warnings.Add("O texto do PDF foi extraído, mas o parser institucional só será ativado após amostras anonimizadas. Envie OFX ou CSV quando o banco disponibilizar.");
        }

        return Task.FromResult(new ParseResult(
            FinancialDocumentType.Unknown,
            null,
            null,
            [],
            warnings,
            extraction.RequiresOcr,
            false,
            null,
            preview));
    }
}
