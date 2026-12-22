using System.Text;

namespace AnamneseExtractor.Core;

/// <summary>
/// The forms store field names with PDF-name style escapes, e.g. "T#C3#A4tigkeit" for "Tätigkeit".
/// This turns them back into readable text.
/// </summary>
public static class PdfNameDecoder
{
    public static string Decode(string? raw)
    {
        if (string.IsNullOrEmpty(raw) || !raw.Contains('#'))
        {
            return raw ?? string.Empty;
        }

        var bytes = new List<byte>(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '#' && i + 2 < raw.Length && IsHex(raw[i + 1]) && IsHex(raw[i + 2]))
            {
                bytes.Add(Convert.ToByte(raw.Substring(i + 1, 2), 16));
                i += 2;
            }
            else
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
            }
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes.ToArray());
        }
        catch (DecoderFallbackException)
        {
            // Not valid UTF-8: the escapes were probably single-byte (Latin-1) characters.
            return Encoding.Latin1.GetString(bytes.ToArray());
        }
    }

    private static bool IsHex(char c) => char.IsAsciiHexDigit(c);
}
