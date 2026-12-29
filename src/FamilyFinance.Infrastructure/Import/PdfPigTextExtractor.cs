using FamilyFinance.Application.Import;
using UglyToad.PdfPig;

namespace FamilyFinance.Infrastructure.Import;

public sealed class PdfPigTextExtractor : IPdfTextExtractor
{
    public PdfExtractionResult Extract(Stream content)
    {
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        using var document = PdfDocument.Open(content);
        var pages = document.GetPages().ToList();
        var text = string.Join(Environment.NewLine, pages.Select(page => page.Text ?? string.Empty));
        var requiresOcr = pages.Count == 0 || pages.All(page => string.IsNullOrWhiteSpace(page.Text));
        return new PdfExtractionResult(text, pages.Count, requiresOcr);
    }
}
