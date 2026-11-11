using System.Globalization;
using System.Text;

namespace SmartX.Client.Services.Reporting;

public sealed class PdfReportDocument
{
    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private readonly List<StringBuilder> _pages = [];
    private StringBuilder Page => _pages[^1];
    private double _y;

    public PdfReportDocument() => NewPage();

    private void NewPage()
    {
        _pages.Add(new StringBuilder());
        Rectangle(0, 0, PageWidth, 100, ".145 .153 .173");
        Rectangle(0, 100, PageWidth, 5, ".722 .969 .894");
        Text(44, 32, "SMART-X", 11, true, ".722 .969 .894");
        Text(44, 64, "Gateway overview report", 23, true, "1 1 1");
        _y = 132;
    }

    public void Paragraph(string text)
    {
        foreach (string line in Wrap(text, 91))
        {
            EnsureSpace(15);
            Text(44, _y, line, 9, false, ".35 .4 .38");
            _y += 15;
        }
        _y += 8;
    }

    public void Section(string title)
    {
        EnsureSpace(85);
        _y += 8;
        Text(44, _y, title, 15, true);
        _y += 23;
    }

    public void Table(string[] headings, double[] widths, IEnumerable<string[]> rows)
    {
        void Header()
        {
            double x = 44;
            for (int index = 0; index < headings.Length; index++)
            {
                Rectangle(x, _y, widths[index], 27, ".89 .96 .93");
                Text(x + 8, _y + 17, headings[index], 9, true);
                x += widths[index];
            }
            _y += 27;
        }

        EnsureSpace(60);
        Header();
        foreach (string[] row in rows)
        {
            var cells = row.Select((cell, index) =>
                Wrap(cell, Math.Max(1, (int)((widths[index] - 16) / 5.4))).ToList()).ToArray();
            int lineCount = cells.Max(cell => cell.Count);
            for (int offset = 0; offset < lineCount;)
            {
                int availableLines = (int)((770 - _y - 14) / 13);
                if (availableLines < 1)
                {
                    NewPage();
                    Header();
                    availableLines = (int)((770 - _y - 14) / 13);
                }
                int count = Math.Min(lineCount - offset, availableLines);
                double height = count * 13 + 14;
                Rectangle(44, _y, widths.Sum(), height, ".972 .98 .976");
                double x = 44;
                for (int column = 0; column < cells.Length; column++)
                {
                    for (int line = 0; line < count; line++)
                    {
                        int sourceLine = offset + line;
                        if (sourceLine < cells[column].Count)
                            Text(x + 8, _y + 17 + line * 13, cells[column][sourceLine], 9);
                    }
                    x += widths[column];
                }
                _y += height;
                Rectangle(44, _y, widths.Sum(), .6, ".83 .88 .85");
                offset += count;
            }
        }
        _y += 15;
    }

    private void EnsureSpace(double height)
    {
        if (_y + height > 770) NewPage();
    }

    private void Rectangle(double x, double top, double width, double height, string colour) =>
        Page.AppendLine(FormattableString.Invariant($"q {colour} rg {x:0.##} {PageHeight - top - height:0.##} {width:0.##} {height:0.##} re f Q"));

    private void Text(double x, double top, string text, double size, bool heading = false, string colour = ".145 .153 .173")
    {
        string escaped = Clean(text).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        Page.AppendLine(FormattableString.Invariant($"BT /{(heading ? "F2" : "F1")} {size:0.##} Tf {colour} rg 1 0 0 1 {x:0.##} {PageHeight - top:0.##} Tm ({escaped}) Tj ET"));
    }

    private static string Clean(string text)
    {
        text = text.Replace('–', '-').Replace('\u2014', '-').Replace('’', '\'').Replace('“', '"').Replace('”', '"');
        return new string(text.Select(character => character is >= ' ' and <= '\u00FF' ? character : '?').ToArray());
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        foreach (string paragraph in text.Replace("\r", "").Split('\n'))
        {
            string remaining = Clean(paragraph);
            while (remaining.Length > width)
            {
                int split = remaining.LastIndexOf(' ', width - 1, width);
                if (split <= 0) split = width;
                yield return remaining[..split];
                remaining = remaining[split..].TrimStart();
            }
            yield return remaining;
        }
    }

    public byte[] Build()
    {
        for (int index = 0; index < _pages.Count; index++)
        {
            _pages[index].AppendLine($"BT /F1 8 Tf .4 .45 .42 rg 1 0 0 1 44 35 Tm (SMART-X   |   Simulation report   |   Page {index + 1} of {_pages.Count}) Tj ET");
        }

        var objects = new List<byte[]>();
        byte[] Bytes(string value) => Encoding.Latin1.GetBytes(value);
        objects.Add(Bytes("<< /Type /Catalog /Pages 2 0 R >>"));
        string kids = string.Join(" ", Enumerable.Range(0, _pages.Count).Select(index => $"{5 + index * 2} 0 R"));
        objects.Add(Bytes($"<< /Type /Pages /Count {_pages.Count} /Kids [{kids}] >>"));
        objects.Add(Bytes("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"));
        objects.Add(Bytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));
        for (int index = 0; index < _pages.Count; index++)
        {
            int contentId = 6 + index * 2;
            objects.Add(Bytes($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentId} 0 R >>"));
            byte[] content = Bytes(_pages[index].ToString());
            objects.Add(Bytes($"<< /Length {content.Length} >>\nstream\n").Concat(content).Concat(Bytes("endstream")).ToArray());
        }
        using var stream = new MemoryStream();
        void Write(string value) => stream.Write(Bytes(value));
        Write("%PDF-1.4\n%âãÏÓ\n");
        var offsets = new List<long> { 0 };
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(stream.Position);
            Write($"{index + 1} 0 obj\n");
            stream.Write(objects[index]);
            Write("\nendobj\n");
        }
        long xref = stream.Position;
        Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1))
            Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return stream.ToArray();
    }
}
