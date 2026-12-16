using System.Globalization;
using System.Text;

namespace ShivaRescue.Application.Reporting.Pdf;

/// <summary>The two standard PDF fonts the report uses. Both are built into every PDF reader, so nothing is embedded.</summary>
public enum PdfFont
{
    Regular,
    Bold,
}

/// <summary>An RGB colour with components from 0 to 1.</summary>
public readonly record struct PdfColor(double R, double G, double B)
{
    public static readonly PdfColor Black = new(0, 0, 0);

    internal string Operands => string.Create(CultureInfo.InvariantCulture, $"{R:0.###} {G:0.###} {B:0.###}");
}

/// <summary>
/// One A4 page. Coordinates are in points (1/72 inch) measured from the <b>top-left</b> corner, which is
/// how a report is laid out; they are converted to PDF's bottom-left origin when drawn.
/// </summary>
public sealed class PdfPage
{
    public const double Width = 595.28;
    public const double Height = 841.89;
    private readonly StringBuilder _content = new();

    internal string Content => _content.ToString();

    /// <summary>Draws one line of text whose baseline is <paramref name="top"/> points below the top edge.</summary>
    public void Text(double left, double top, string text, PdfFont font, double size, PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(text);
        var fontName = font == PdfFont.Bold ? "F2" : "F1";
        Append($"BT {color.Operands} rg /{fontName} {Number(size)} Tf {Number(left)} {Number(Height - top)} Td ({PdfText.Escape(text)}) Tj ET");
    }

    /// <summary>Fills a rectangle whose top-left corner is at (<paramref name="left"/>, <paramref name="top"/>).</summary>
    public void FillRectangle(double left, double top, double width, double height, PdfColor color) =>
        Append($"{color.Operands} rg {Number(left)} {Number(Height - top - height)} {Number(width)} {Number(height)} re f");

    public void Line(double left, double top, double right, double thickness, PdfColor color) =>
        Append($"{color.Operands} RG {Number(thickness)} w {Number(left)} {Number(Height - top)} m {Number(right)} {Number(Height - top)} l S");

    private void Append(string operators) => _content.Append(operators).Append('\n');

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A minimal PDF 1.4 writer: A4 pages, the standard Helvetica fonts with WinAnsi encoding (covers English
/// and Dutch, including é, ë and €), filled rectangles and lines. No third-party dependency, no compression,
/// so the output is deterministic and can be inspected in a text editor.
/// </summary>
public sealed class PdfDocument
{
    private readonly List<PdfPage> _pages = [];

    public IReadOnlyList<PdfPage> Pages => _pages;

    public PdfPage AddPage()
    {
        var page = new PdfPage();
        _pages.Add(page);
        return page;
    }

    /// <summary>Writes the document. <paramref name="created"/> becomes the PDF creation date.</summary>
    public void Save(Stream output, string title, DateTimeOffset created)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_pages.Count == 0)
        {
            throw new InvalidOperationException("A PDF needs at least one page.");
        }

        var objects = BuildObjects(title, created);
        PdfFileWriter.Write(output, objects);
    }

    /// <summary>Object 1 catalog, 2 page tree, 3-4 fonts, 5 info, then a page and its content stream per page.</summary>
    private List<string> BuildObjects(string title, DateTimeOffset created)
    {
        var kids = string.Join(' ', _pages.Select((_, i) => $"{FirstPageObject + (2 * i)} 0 R"));
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            $"<< /Title ({PdfText.Escape(title)}) /Producer (Shiva Rescue OS) /CreationDate ({PdfDate(created)}) >>",
        };
        objects.AddRange(_pages.SelectMany((page, i) => PageObjects(page, FirstPageObject + (2 * i))));
        return objects;
    }

    private const int FirstPageObject = 6;

    private static IEnumerable<string> PageObjects(PdfPage page, int pageObject)
    {
        var mediaBox = string.Create(CultureInfo.InvariantCulture, $"[0 0 {PdfPage.Width} {PdfPage.Height}]");
        yield return $"<< /Type /Page /Parent 2 0 R /MediaBox {mediaBox} /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {pageObject + 1} 0 R >>";
        var content = page.Content;
        yield return $"<< /Length {PdfText.Encoding.GetByteCount(content)} >>\nstream\n{content}endstream";
    }

    private static string PdfDate(DateTimeOffset at) =>
        "D:" + at.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";
}

/// <summary>Serialises numbered objects with a cross-reference table, as the PDF format requires.</summary>
internal static class PdfFileWriter
{
    public static void Write(Stream output, IReadOnlyList<string> objects)
    {
        var offsets = new List<long>(objects.Count);
        var position = 0L;
        position += Emit(output, "%PDF-1.4\n%âãÏÓ\n");
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(position);
            position += Emit(output, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        Emit(output, CrossReference(offsets, position));
    }

    private static string CrossReference(List<long> offsets, long startXref)
    {
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{startXref}\n%%EOF\n");
        return table.ToString();
    }

    private static int Emit(Stream output, string text)
    {
        var bytes = PdfText.Encoding.GetBytes(text);
        output.Write(bytes);
        return bytes.Length;
    }
}
