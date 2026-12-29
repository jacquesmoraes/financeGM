using UglyToad.PdfPig;

namespace FamilyFinance.Infrastructure.Import;

internal static class PdfTextLines
{
    public static IReadOnlyList<string> Read(Stream content)
    {
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        using var document = PdfDocument.Open(content);
        var lines = new List<string>();
        foreach (var page in document.GetPages())
        {
            var words = page.GetWords().ToList();
            var pageLines = words
                .GroupBy(word => Math.Round(word.BoundingBox.Bottom, 0))
                .OrderByDescending(group => group.Key)
                .Select(group => string.Join(" ", group.OrderBy(word => word.BoundingBox.Left).Select(word => word.Text)));
            lines.AddRange(pageLines);
        }

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        return lines;
    }
}
