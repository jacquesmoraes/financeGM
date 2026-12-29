using System.Text;
using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Import;

public sealed class DocumentFormatDetector : IDocumentFormatDetector
{
    public DocumentDetection Detect(string fileName, ReadOnlySpan<byte> header)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var ascii = Encoding.ASCII.GetString(header);

        if (header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46)
        {
            return new DocumentDetection(DocumentFormat.Pdf, false);
        }

        if (ascii.Contains("OFXHEADER", StringComparison.OrdinalIgnoreCase)
            || ascii.Contains("<OFX>", StringComparison.OrdinalIgnoreCase)
            || extension is ".ofx" or ".qfx")
        {
            return new DocumentDetection(DocumentFormat.Ofx, true);
        }

        if (extension is ".csv" || LooksLikeCsv(ascii))
        {
            return new DocumentDetection(DocumentFormat.Csv, true);
        }

        if (extension is ".pdf")
        {
            return new DocumentDetection(DocumentFormat.Pdf, false);
        }

        throw new InvalidOperationException("Formato não suportado. Envie PDF, OFX ou CSV.");
    }

    private static bool LooksLikeCsv(string sample)
    {
        var firstLine = sample.Split('\n', 2)[0];
        return firstLine.Contains(';') || firstLine.Contains(',');
    }
}
