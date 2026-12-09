using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace RateAnalyser.Api.Export;

public class XlsxCell
{
    public string? Text { get; }
    public decimal? Number { get; }
    public bool Bold { get; }

    private XlsxCell(string? text, decimal? number, bool bold) { Text = text; Number = number; Bold = bold; }

    public static XlsxCell T(string text, bool bold = false) => new(text, null, bold);
    public static XlsxCell N(decimal number, bool bold = false) => new(null, number, bold);
}

/// <summary>Writes a one-sheet .xlsx using only System.IO.Compression. No third-party package.</summary>
public class XlsxWriter
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private readonly List<List<XlsxCell>> _rows = new();
    private readonly string _sheetName;
    private readonly double[] _columnWidths;

    public XlsxWriter(string sheetName, params double[] columnWidths)
    {
        _sheetName = SafeSheetName(sheetName);
        _columnWidths = columnWidths;
    }

    public void AddRow(params XlsxCell[] cells) => _rows.Add(cells.ToList());
    public void AddBlankRow() => _rows.Add(new List<XlsxCell>());

    public byte[] Build()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml",
@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">
<Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>
<Default Extension=""xml"" ContentType=""application/xml""/>
<Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>
<Override PartName=""/xl/worksheets/sheet1.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
<Override PartName=""/xl/styles.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml""/>
</Types>");
            Add(zip, "_rels/.rels",
@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
<Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""xl/workbook.xml""/>
</Relationships>");
            Add(zip, "xl/workbook.xml",
$@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
<sheets><sheet name=""{System.Security.SecurityElement.Escape(_sheetName)}"" sheetId=""1"" r:id=""rId1""/></sheets>
</workbook>");
            Add(zip, "xl/_rels/workbook.xml.rels",
@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
<Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet1.xml""/>
<Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"" Target=""styles.xml""/>
</Relationships>");
            Add(zip, "xl/styles.xml",
@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
<fonts count=""2""><font><sz val=""11""/><name val=""Calibri""/></font><font><b/><sz val=""11""/><name val=""Calibri""/></font></fonts>
<fills count=""2""><fill><patternFill patternType=""none""/></fill><fill><patternFill patternType=""gray125""/></fill></fills>
<borders count=""1""><border><left/><right/><top/><bottom/><diagonal/></border></borders>
<cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs>
<cellXfs count=""2""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0""/><xf numFmtId=""0"" fontId=""1"" fillId=""0"" borderId=""0"" xfId=""0"" applyFont=""1""/></cellXfs>
<cellStyles count=""1""><cellStyle name=""Normal"" xfId=""0"" builtinId=""0""/></cellStyles>
</styleSheet>");
            Add(zip, "xl/worksheets/sheet1.xml", BuildSheetXml());
        }
        return ms.ToArray();
    }

    private string BuildSheetXml()
    {
        var sheetData = new XElement(Main + "sheetData");
        for (var r = 0; r < _rows.Count; r++)
        {
            var rowEl = new XElement(Main + "row", new XAttribute("r", r + 1));
            for (var c = 0; c < _rows[r].Count; c++)
            {
                var cell = _rows[r][c];
                var cEl = new XElement(Main + "c", new XAttribute("r", ColumnName(c) + (r + 1)));
                if (cell.Bold) cEl.Add(new XAttribute("s", 1));
                if (cell.Number is not null)
                    cEl.Add(new XElement(Main + "v", cell.Number.Value.ToString(CultureInfo.InvariantCulture)));
                else
                {
                    cEl.Add(new XAttribute("t", "inlineStr"));
                    var t = new XElement(Main + "t", cell.Text ?? "");
                    t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    cEl.Add(new XElement(Main + "is", t));
                }
                rowEl.Add(cEl);
            }
            sheetData.Add(rowEl);
        }

        var ws = new XElement(Main + "worksheet");
        if (_columnWidths.Length > 0)
        {
            var cols = new XElement(Main + "cols");
            for (var i = 0; i < _columnWidths.Length; i++)
                cols.Add(new XElement(Main + "col",
                    new XAttribute("min", i + 1), new XAttribute("max", i + 1),
                    new XAttribute("width", _columnWidths[i].ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("customWidth", 1)));
            ws.Add(cols);
        }
        ws.Add(sheetData);
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), ws).Declaration + "\n" + ws.ToString(SaveOptions.DisableFormatting);
    }

    private static void Add(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string ColumnName(int index)
    {
        var s = "";
        index++;
        while (index > 0) { var m = (index - 1) % 26; s = (char)('A' + m) + s; index = (index - 1) / 26; }
        return s;
    }

    private static string SafeSheetName(string name)
    {
        var bad = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var cleaned = new string(name.Where(c => !bad.Contains(c)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "Sheet1";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }
}
