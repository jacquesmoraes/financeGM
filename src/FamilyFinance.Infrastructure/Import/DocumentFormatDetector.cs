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
            return new DocumentDetection(FamilyFinance.Core.Enums.DocumentFormat.Pdf, false);
        }

        if (ascii.Contains("OFXHEADER", StringComparison.OrdinalIgnoreCase)
            || ascii.Contains("<OFX>", StringComparison.OrdinalIgnoreCase)
            || extension is ".ofx" or ".qfx")
        {
            return new DocumentDetection(FamilyFinance.Core.Enums.DocumentFormat.Ofx, true);
        }

        if (extension is ".xlsx" || LooksLikeXlsx(header, extension))
        {
            return new DocumentDetection(FamilyFinance.Core.Enums.DocumentFormat.Xlsx, false);
        }

        if (extension is ".xls" || LooksLikeXls(header))
        {
            throw new InvalidOperationException("Planilhas .xls não são suportadas. Salve o arquivo como .xlsx.");
        }

        if (extension is ".csv" || LooksLikeCsv(ascii))
        {
            return new DocumentDetection(FamilyFinance.Core.Enums.DocumentFormat.Csv, true);
        }

        if (extension is ".pdf")
        {
            return new DocumentDetection(FamilyFinance.Core.Enums.DocumentFormat.Pdf, false);
        }

        throw new InvalidOperationException("Formato não suportado. Envie PDF, OFX, CSV ou XLSX.");
    }

    private static bool LooksLikeCsv(string sample)
    {
        var firstLine = sample.Split('\n', 2)[0];
        return firstLine.Contains(';') || firstLine.Contains(',');
    }

    private static bool LooksLikeXlsx(ReadOnlySpan<byte> header, string extension)
        => extension is ".xlsx"
            && header.Length >= 4
            && header[0] == 0x50
            && header[1] == 0x4B
            && header[2] == 0x03
            && header[3] == 0x04;

    private static bool LooksLikeXls(ReadOnlySpan<byte> header)
        => header.Length >= 8
            && header[0] == 0xD0
            && header[1] == 0xCF
            && header[2] == 0x11
            && header[3] == 0xE0;
}
