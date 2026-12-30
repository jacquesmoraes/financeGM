using FamilyFinance.Application.Import;

namespace FamilyFinance.Infrastructure.Import;

public sealed class ClosedXmlSpreadsheetTextExtractor : ISpreadsheetTextExtractor
{
    public string? ExtractSample(Stream content) => XlsxWorkbookReader.ReadSample(content);
}
