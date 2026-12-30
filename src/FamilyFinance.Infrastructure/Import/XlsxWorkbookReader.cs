using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace FamilyFinance.Infrastructure.Import;

public sealed record XlsxTable(
    IReadOnlyList<string> Headers,
    string Csv,
    IReadOnlyList<string> Warnings,
    string SheetName);

public static class XlsxWorkbookReader
{
    public static XlsxTable Read(Stream content)
    {
        content.Position = 0;
        using var workbook = Open(content);
        var sheets = workbook.Worksheets.Where(x => x.Visibility == XLWorksheetVisibility.Visible).ToList();
        if (sheets.Count == 0)
        {
            sheets = workbook.Worksheets.ToList();
        }

        if (sheets.Count == 0)
        {
            return new XlsxTable([], string.Empty, ["A planilha não possui abas legíveis."], string.Empty);
        }

        var warnings = new List<string>();
        if (sheets.Count > 1)
        {
            warnings.Add($"A planilha possui {sheets.Count} abas. A leitura usa a primeira aba visível.");
        }

        var sheet = sheets[0];
        var used = sheet.RangeUsed();
        if (used is null)
        {
            return new XlsxTable([], string.Empty, ["A planilha está vazia."], sheet.Name);
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var row in used.Rows())
        {
            var values = row.Cells(1, used.ColumnCount()).Select(FormatCell).ToList();
            if (values.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            rows.Add(values);
        }

        if (rows.Count == 0)
        {
            return new XlsxTable([], string.Empty, ["A planilha está vazia."], sheet.Name);
        }

        var headers = rows[0].Select((value, index) => string.IsNullOrWhiteSpace(value) ? $"Coluna{index + 1}" : value.Trim()).ToList();
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(';', headers.Select(Escape)));
        foreach (var row in rows.Skip(1))
        {
            var cells = headers.Select((_, index) => index < row.Count ? row[index] : string.Empty);
            csv.AppendLine(string.Join(';', cells.Select(Escape)));
        }

        return new XlsxTable(headers, csv.ToString(), warnings, sheet.Name);
    }

    public static string? ReadSample(Stream content)
    {
        var table = Read(content);
        var body = string.IsNullOrWhiteSpace(table.Csv)
            ? (table.Warnings.Count == 0 ? null : string.Join(" ", table.Warnings))
            : table.Csv;
        if (string.IsNullOrWhiteSpace(table.SheetName) && string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        var sample = string.IsNullOrWhiteSpace(table.SheetName) ? body : $"{table.SheetName}\n{body}";
        return sample is { Length: > 4000 } ? sample[..4000] : sample;
    }

    private static XLWorkbook Open(Stream content)
    {
        try
        {
            return new XLWorkbook(content);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException("Não foi possível ler a planilha XLSX.", ex);
        }
    }

    private static string FormatCell(IXLCell cell)
    {
        if (cell.IsEmpty())
        {
            return string.Empty;
        }

        if (cell.DataType == XLDataType.DateTime && cell.TryGetValue(out DateTime dateTime))
        {
            return dateTime.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        if (cell.DataType == XLDataType.Number
            && LooksLikeDateFormat(cell.Style.DateFormat.Format)
            && cell.TryGetValue(out double serial))
        {
            return DateTime.FromOADate(serial).ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        if (cell.DataType == XLDataType.Number && cell.TryGetValue(out double number))
        {
            return number.ToString(CultureInfo.InvariantCulture);
        }

        if (cell.DataType == XLDataType.Boolean && cell.TryGetValue(out bool flag))
        {
            return flag ? "true" : "false";
        }

        var formatted = cell.GetFormattedString();
        return string.IsNullOrWhiteSpace(formatted) ? cell.GetString().Trim() : formatted.Trim();
    }

    private static bool LooksLikeDateFormat(string? format)
        => !string.IsNullOrWhiteSpace(format)
            && (format.Contains('d', StringComparison.OrdinalIgnoreCase)
                || format.Contains('m', StringComparison.OrdinalIgnoreCase)
                || format.Contains('y', StringComparison.OrdinalIgnoreCase));

    private static string Escape(string value)
    {
        if (value.Contains(';') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
