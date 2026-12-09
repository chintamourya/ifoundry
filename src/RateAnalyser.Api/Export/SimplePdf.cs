using System.Globalization;
using System.Text;

namespace RateAnalyser.Api.Export;

/// <summary>
/// Dependency-free PDF writer for simple report pages (A4, built-in Helvetica).
/// Limitation: Latin-1 characters only; anything else prints as "?". For Arabic or other scripts,
/// replace this class with a PDF library that embeds a font (the rest of the API will not change).
/// </summary>
public class SimplePdf
{
    private const double PageW = 595, PageH = 842, Margin = 50, Col2X = 230, RightX = 545;
    private readonly List<StringBuilder> _pages = new();
    private StringBuilder _cur = new();
    private double _y;

    public SimplePdf() => NewPage();

    private void NewPage()
    {
        _cur = new StringBuilder();
        _pages.Add(_cur);
        _y = PageH - Margin;
    }

    private void Ensure(double needed)
    {
        if (_y - needed < Margin + 20) NewPage();
    }

    public void Title(string text)
    {
        Ensure(34);
        _y -= 18;
        Text(_cur, text, Margin, _y, 18, bold: true);
        _y -= 14;
    }

    public void Section(string text)
    {
        Ensure(40);
        _y -= 20;
        Text(_cur, text, Margin, _y, 13, bold: true);
        _y -= 8;
    }

    public void Line(string text, double size = 10)
    {
        foreach (var part in Wrap(text, 95))
        {
            Ensure(16);
            _y -= 13;
            Text(_cur, part, Margin, _y, size, bold: false);
        }
    }

    public void BigValue(string label, string value)
    {
        Ensure(60);
        _y -= 14;
        Text(_cur, label, Margin, _y, 10, bold: false);
        _y -= 26;
        Text(_cur, value, Margin, _y, 24, bold: true);
        _y -= 8;
    }

    /// <summary>Two-column row. header=true draws a shaded header row.</summary>
    public void Row(string left, string right, bool header = false)
    {
        var leftLines = Wrap(left, 28);
        var rightLines = Wrap(right, 48);
        var lines = Math.Max(leftLines.Count, rightLines.Count);
        var height = lines * 13 + 8;
        Ensure(height);

        var top = _y;
        if (header)
            _cur.Append(string.Create(CultureInfo.InvariantCulture,
                $"0.89 0.93 0.98 rg {Margin:0.##} {top - height + 2:0.##} {RightX - Margin:0.##} {height:0.##} re f 0 g\n"));

        for (var i = 0; i < lines; i++)
        {
            var y = top - 14 - i * 13;
            if (i < leftLines.Count) Text(_cur, leftLines[i], Margin + 4, y, 10, header);
            if (i < rightLines.Count) Text(_cur, rightLines[i], Col2X, y, 10, header);
        }
        _y = top - height;
        _cur.Append(string.Create(CultureInfo.InvariantCulture,
            $"0.85 G 0.5 w {Margin:0.##} {_y + 2:0.##} m {RightX:0.##} {_y + 2:0.##} l S 0 G\n"));
    }

    public void Space(double h = 8) => _y -= h;

    private static void Text(StringBuilder sb, string text, double x, double y, double size, bool bold)
    {
        sb.Append(string.Create(CultureInfo.InvariantCulture,
            $"BT /{(bold ? "F2" : "F1")} {size:0.##} Tf {x:0.##} {y:0.##} Td ({Escape(text)}) Tj ET\n"));
    }

    private static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (ch == '\\' || ch == '(' || ch == ')') sb.Append('\\').Append(ch);
            else if (ch < 32) sb.Append(' ');
            else if (ch > 255) sb.Append('?');
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    private static List<string> Wrap(string text, int max)
    {
        var result = new List<string>();
        text ??= "";
        var current = new StringBuilder();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            while (w.Length > max)
            {
                if (current.Length > 0) { result.Add(current.ToString()); current.Clear(); }
                result.Add(w[..max]);
                w = w[max..];
            }
            if (current.Length + w.Length + (current.Length > 0 ? 1 : 0) > max)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(w);
        }
        if (current.Length > 0 || result.Count == 0) result.Add(current.ToString());
        return result;
    }

    public byte[] Build()
    {
        var total = _pages.Count;
        for (var i = 0; i < total; i++)
            Text(_pages[i], $"Page {i + 1} of {total}", PageW / 2 - 25, 28, 8, bold: false);

        using var ms = new MemoryStream();
        var offsets = new List<long>();
        void Write(string s) { var b = Encoding.Latin1.GetBytes(s); ms.Write(b, 0, b.Length); }
        void Obj(string body) { offsets.Add(ms.Position); Write($"{offsets.Count} 0 obj\n{body}\nendobj\n"); }

        Write("%PDF-1.4\n");
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(" ", Enumerable.Range(0, total).Select(i => $"{5 + 2 * i} 0 R"));
        Obj($"<< /Type /Pages /Kids [{kids}] /Count {total} >>");
        Obj("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Obj("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        for (var i = 0; i < total; i++)
        {
            Obj($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageW:0} {PageH:0}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {6 + 2 * i} 0 R >>");
            var content = _pages[i].ToString();
            Obj($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        var xref = ms.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Write($"{o:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }
}
