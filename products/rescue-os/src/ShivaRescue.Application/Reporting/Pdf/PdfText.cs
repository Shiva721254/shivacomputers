using System.Text;

namespace ShivaRescue.Application.Reporting.Pdf;

/// <summary>
/// Text handling for the standard Helvetica fonts: WinAnsi (Windows-1252) encoding, string escaping,
/// width measurement from the Adobe font metrics, and word wrapping.
/// </summary>
public static class PdfText
{
    /// <summary>
    /// The file is written byte-for-character: every character of the PDF source is already a WinAnsi byte value
    /// (0-255), so Latin-1 writes it unchanged.
    /// </summary>
    internal static readonly Encoding Encoding = Encoding.Latin1;

    private const char Unmappable = '?';
    private const int FallbackWidth = 556;

    /// <summary>Characters whose Windows-1252 code differs from their Unicode code point (0x80-0x9F range).</summary>
    private static readonly Dictionary<char, char> WinAnsiSpecials = new()
    {
        ['€'] = '\u0080', ['‚'] = '\u0082', ['„'] = '\u0084', ['…'] = '\u0085', ['‘'] = '\u0091', ['’'] = '\u0092',
        ['“'] = '\u0093', ['”'] = '\u0094', ['•'] = '\u0095', ['–'] = '\u0096', ['—'] = '\u0097', ['™'] = '\u0099',
    };

    /// <summary>Maps to WinAnsi and escapes the characters PDF strings reserve: <c>( ) \</c>.</summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            var mapped = ToWinAnsi(c);
            if (mapped is '(' or ')' or '\\')
            {
                result.Append('\\');
            }

            result.Append(mapped);
        }

        return result.ToString();
    }

    /// <summary>Width of <paramref name="text"/> in points at the given font size.</summary>
    public static double Width(string text, PdfFont font, double size)
    {
        ArgumentNullException.ThrowIfNull(text);
        var widths = font == PdfFont.Bold ? HelveticaMetrics.Bold : HelveticaMetrics.Regular;
        var units = 0;
        foreach (var c in text)
        {
            units += c is >= ' ' and <= '~' ? widths[c - ' '] : FallbackWidth;
        }

        return units * size / 1000.0;
    }

    /// <summary>Splits text into lines no wider than <paramref name="maxWidth"/>; a word longer than a line is cut.</summary>
    public static IReadOnlyList<string> Wrap(string text, PdfFont font, double size, double maxWidth)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (Width(candidate, font, size) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            current = StartNewLine(lines, current, word, (font, size, maxWidth));
        }

        lines.Add(current);
        return lines;
    }

    private static string StartNewLine(List<string> lines, string current, string word, (PdfFont Font, double Size, double MaxWidth) box)
    {
        if (current.Length > 0)
        {
            lines.Add(current);
        }

        while (Width(word, box.Font, box.Size) > box.MaxWidth && word.Length > 1)
        {
            var fit = FittingLength(word, box);
            lines.Add(word[..fit]);
            word = word[fit..];
        }

        return word;
    }

    private static int FittingLength(string word, (PdfFont Font, double Size, double MaxWidth) box)
    {
        var length = word.Length - 1;
        while (length > 1 && Width(word[..length], box.Font, box.Size) > box.MaxWidth)
        {
            length--;
        }

        return length;
    }

    private static char ToWinAnsi(char c)
    {
        if (c is >= ' ' and <= '~' or >= ' ' and <= 'ÿ')
        {
            return c;
        }

        return WinAnsiSpecials.TryGetValue(c, out var mapped) ? mapped : Unmappable;
    }
}

/// <summary>Glyph widths (1/1000 em) of Helvetica and Helvetica-Bold for the printable ASCII range, from the Adobe AFM files.</summary>
internal static class HelveticaMetrics
{
    public static readonly int[] Regular =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, // space to /
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, // 0 to ?
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, // @ to O
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, // P to _
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, // ` to o
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, // p to ~
    ];

    public static readonly int[] Bold =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, // space to /
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611, // 0 to ?
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, // @ to O
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556, // P to _
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, // ` to o
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584, // p to ~
    ];
}
