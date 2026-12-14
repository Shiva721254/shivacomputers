using System.Globalization;

namespace ShivaRescue.Application.Reporting.Pdf;

/// <summary>Colours and sizes of the customer report, in one place.</summary>
internal static class ReportStyle
{
    public const double Margin = 50;
    public const double ContentWidth = PdfPage.Width - (2 * Margin);
    public const double BodySize = 9.5;
    public const double SmallSize = 8;
    public const double LineGap = 1.35;
    public const double FooterTop = PdfPage.Height - 32;
    public const double BottomLimit = FooterTop - 18;

    public static readonly PdfColor Brand = new(0.098, 0.255, 0.447);
    public static readonly PdfColor Muted = new(0.4, 0.42, 0.45);
    public static readonly PdfColor Rule = new(0.82, 0.84, 0.87);
    public static readonly PdfColor HeaderFill = new(0.93, 0.95, 0.97);

    public static double Leading(double size) => size * LineGap;
}

/// <summary>A text run: what to write, in which font, size and colour.</summary>
internal readonly record struct TextStyle(PdfFont Font, double Size, PdfColor Color)
{
    public static TextStyle Body => new(PdfFont.Regular, ReportStyle.BodySize, PdfColor.Black);

    public static TextStyle Strong => new(PdfFont.Bold, ReportStyle.BodySize, PdfColor.Black);

    public static TextStyle Small => new(PdfFont.Regular, ReportStyle.SmallSize, ReportStyle.Muted);
}

/// <summary>One table cell: wrapped lines in a style, plus an optional coloured marker in front.</summary>
internal sealed record TableCell(IReadOnlyList<(string Text, TextStyle Style)> Parts, PdfColor? Marker = null);

/// <summary>
/// Lays content out top to bottom over as many A4 pages as needed: it keeps a cursor, starts a new page
/// when a block does not fit, repeats a table's header row on the new page, and adds the page footers last.
/// </summary>
internal sealed class ReportFlow
{
    private const double CellPadding = 4;
    private const double MarkerSize = 6;
    private readonly PdfDocument _document = new();
    private PdfPage _page;
    private double _top;

    public ReportFlow()
    {
        _page = _document.AddPage();
        _top = ReportStyle.Margin;
    }

    public PdfDocument Document => _document;

    public void Space(double points) => _top += points;

    public void Rule()
    {
        _page.Line(ReportStyle.Margin, _top, ReportStyle.Margin + ReportStyle.ContentWidth, 0.8, ReportStyle.Rule);
        _top += 10;
    }

    /// <summary>Wrapped paragraph across the content width, optionally indented.</summary>
    public void Paragraph(string text, TextStyle style, double indent = 0)
    {
        var lines = PdfText.Wrap(text, style.Font, style.Size, ReportStyle.ContentWidth - indent);
        EnsureRoom(lines.Count * ReportStyle.Leading(style.Size));
        foreach (var line in lines)
        {
            _top += ReportStyle.Leading(style.Size);
            _page.Text(ReportStyle.Margin + indent, _top, line, style.Font, style.Size, style.Color);
        }
    }

    /// <summary>Paragraph with a coloured bar on its left edge, used for the overall verdict.</summary>
    public void Callout(string text, TextStyle style, PdfColor bar)
    {
        const double barWidth = 4;
        const double indent = 12;
        var height = PdfText.Wrap(text, style.Font, style.Size, ReportStyle.ContentWidth - indent).Count * ReportStyle.Leading(style.Size);
        EnsureRoom(height + 4);
        _page.FillRectangle(ReportStyle.Margin, _top + 2, barWidth, height + 2, bar);
        Paragraph(text, style, indent);
        _top += 4;
    }

    public void Heading(string text)
    {
        EnsureRoom(40);
        _top += 14;
        Paragraph(text, new TextStyle(PdfFont.Bold, 12.5, ReportStyle.Brand));
        _top += 4;
    }

    /// <summary>Label and value pairs in two columns, without cell borders.</summary>
    public void KeyValues(IEnumerable<(string Label, string Value)> rows, double labelWidth)
    {
        var leading = ReportStyle.Leading(ReportStyle.BodySize) + 2;
        foreach (var (label, value) in rows)
        {
            var lines = PdfText.Wrap(value, PdfFont.Regular, ReportStyle.BodySize, ReportStyle.ContentWidth - labelWidth);
            EnsureRoom(lines.Count * leading);
            _page.Text(ReportStyle.Margin, _top + leading, label, PdfFont.Bold, ReportStyle.BodySize, PdfColor.Black);
            foreach (var line in lines)
            {
                _top += leading;
                _page.Text(ReportStyle.Margin + labelWidth, _top, line, PdfFont.Regular, ReportStyle.BodySize, PdfColor.Black);
            }
        }
    }

    /// <summary>A table with a header row that repeats on every new page.</summary>
    public void Table(IReadOnlyList<double> widths, IReadOnlyList<TableCell> header, IEnumerable<IReadOnlyList<TableCell>> rows)
    {
        Row(header, widths, ReportStyle.HeaderFill, separator: true);
        foreach (var row in rows)
        {
            if (!Fits(RowHeight(row, widths)))
            {
                NewPage();
                Row(header, widths, ReportStyle.HeaderFill, separator: true);
            }

            Row(row, widths, fill: null, separator: true);
        }
    }

    /// <summary>Adds "Shiva Computers · job" and "Page x of y" to every page once the page count is known.</summary>
    public void Footers(string left, string pageFormat)
    {
        var total = _document.Pages.Count;
        for (var i = 0; i < total; i++)
        {
            var page = _document.Pages[i];
            var pageText = string.Format(CultureInfo.InvariantCulture, pageFormat, i + 1, total);
            var right = ReportStyle.Margin + ReportStyle.ContentWidth - PdfText.Width(pageText, PdfFont.Regular, ReportStyle.SmallSize);
            page.Line(ReportStyle.Margin, ReportStyle.FooterTop - 10, ReportStyle.Margin + ReportStyle.ContentWidth, 0.5, ReportStyle.Rule);
            page.Text(ReportStyle.Margin, ReportStyle.FooterTop, left, PdfFont.Regular, ReportStyle.SmallSize, ReportStyle.Muted);
            page.Text(right, ReportStyle.FooterTop, pageText, PdfFont.Regular, ReportStyle.SmallSize, ReportStyle.Muted);
        }
    }

    public static TableCell Cell(string text, TextStyle style, PdfColor? marker = null) => new([(text, style)], marker);

    private void Row(IReadOnlyList<TableCell> cells, IReadOnlyList<double> widths, PdfColor? fill, bool separator)
    {
        var height = RowHeight(cells, widths);
        EnsureRoom(height);
        if (fill is { } color)
        {
            _page.FillRectangle(ReportStyle.Margin, _top, ReportStyle.ContentWidth, height, color);
        }

        var left = ReportStyle.Margin;
        for (var i = 0; i < cells.Count; i++)
        {
            DrawCell(cells[i], left, widths[i]);
            left += widths[i];
        }

        _top += height;
        DrawSeparator(separator);
    }

    private void DrawSeparator(bool separator)
    {
        if (separator)
        {
            _page.Line(ReportStyle.Margin, _top, ReportStyle.Margin + ReportStyle.ContentWidth, 0.5, ReportStyle.Rule);
        }
    }

    private void DrawCell(TableCell cell, double left, double width)
    {
        var textLeft = left + CellPadding + (cell.Marker is null ? 0 : MarkerSize + 4);
        var top = _top + CellPadding;
        if (cell.Marker is { } marker)
        {
            var baseline = top + ReportStyle.Leading(cell.Parts[0].Style.Size);
            _page.FillRectangle(left + CellPadding, baseline - MarkerSize - 0.5, MarkerSize, MarkerSize, marker);
        }

        foreach (var (text, style) in cell.Parts)
        {
            foreach (var line in PdfText.Wrap(text, style.Font, style.Size, CellTextWidth(cell, width)))
            {
                top += ReportStyle.Leading(style.Size);
                _page.Text(textLeft, top, line, style.Font, style.Size, style.Color);
            }
        }
    }

    private static double RowHeight(IReadOnlyList<TableCell> cells, IReadOnlyList<double> widths) =>
        cells.Select((cell, i) => CellHeight(cell, widths[i])).Max() + (2 * CellPadding) + 2;

    private static double CellHeight(TableCell cell, double width) =>
        cell.Parts.Sum(p => PdfText.Wrap(p.Text, p.Style.Font, p.Style.Size, CellTextWidth(cell, width)).Count * ReportStyle.Leading(p.Style.Size));

    private static double CellTextWidth(TableCell cell, double width) =>
        width - (2 * CellPadding) - (cell.Marker is null ? 0 : MarkerSize + 4);

    private bool Fits(double height) => _top + height <= ReportStyle.BottomLimit;

    private void EnsureRoom(double height)
    {
        if (!Fits(height))
        {
            NewPage();
        }
    }

    private void NewPage()
    {
        _page = _document.AddPage();
        _top = ReportStyle.Margin;
    }
}
