using System.Text;

namespace FamilyFinance.Infrastructure.Import;

public static class DocumentTextDecoder
{
    static DocumentTextDecoder()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        var header = Encoding.ASCII.GetString(bytes.AsSpan(0, Math.Min(bytes.Length, 400)));
        if (header.Contains("CHARSET:1252", StringComparison.OrdinalIgnoreCase)
            || header.Contains("CHARSET: 1252", StringComparison.OrdinalIgnoreCase))
        {
            return Windows1252().GetString(bytes);
        }

        if (IsValidUtf8(bytes))
        {
            return Encoding.UTF8.GetString(bytes);
        }

        return Windows1252().GetString(bytes);
    }

    public static Encoding Windows1252()
    {
        try
        {
            return Encoding.GetEncoding(1252);
        }
        catch (Exception)
        {
            return Encoding.Latin1;
        }
    }

    private static bool IsValidUtf8(byte[] bytes)
    {
        try
        {
            _ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
