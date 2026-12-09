using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace RateAnalyser.Api.Export;

/// <summary>
/// Minimal .xlsx reader (first worksheet only, values as text). No third-party package needed.
/// Handles shared strings, inline strings and numbers. Formulas are read as their cached value.
/// </summary>
public static class XlsxReader
{
    /// <summary>Upper bound for the XML text of one part. A small zip can expand enormously, so this is enforced while reading.</summary>
    private const long MaxXmlCharacters = 50_000_000;
    private const int MaxColumns = 500;

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<List<string>> ReadFirstSheet(Stream input, int maxRows = int.MaxValue)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);

        var sharedStrings = ReadSharedStrings(zip);
        var sheetPath = FindFirstSheetPath(zip);
        var entry = zip.GetEntry(sheetPath) ?? throw new InvalidDataException("Worksheet not found in the workbook.");

        var sheet = LoadXml(entry);

        var rows = new List<List<string>>();
        foreach (var r in sheet.Descendants(Main + "row"))
        {
            if (rows.Count >= maxRows) throw new ImportLimitException(maxRows);
            var row = new List<string>();
            var nextCol = 0;
            foreach (var c in r.Elements(Main + "c"))
            {
                // The r="B7" attribute is optional in the file format; without it the cell follows the previous one.
                var refText = (string?)c.Attribute("r");
                var col = string.IsNullOrEmpty(refText) ? nextCol : ColumnIndex(refText);
                if (col >= MaxColumns) throw new InvalidDataException($"The sheet has more than {MaxColumns} columns.");
                nextCol = col + 1;
                while (row.Count < col) row.Add("");

                var type = (string?)c.Attribute("t");
                string value;
                if (type == "inlineStr")
                    value = string.Concat(c.Descendants(Main + "t").Select(t => t.Value));
                else
                {
                    var v = (string?)c.Element(Main + "v") ?? "";
                    value = type == "s" && int.TryParse(v, out var idx) && idx >= 0 && idx < sharedStrings.Count
                        ? sharedStrings[idx]
                        : v;
                }
                if (col < row.Count) row[col] = value; else row.Add(value);
            }
            rows.Add(row);
        }
        return rows;
    }

    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var list = new List<string>();
        var entry = zip.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return list;
        var doc = LoadXml(entry);
        foreach (var si in doc.Root!.Elements(Main + "si"))
            // <t> directly, or inside rich-text runs <r>; phonetic hints (<rPh>) are not part of the value.
            list.Add(string.Concat(si.Elements(Main + "t").Concat(si.Elements(Main + "r").Elements(Main + "t")).Select(t => t.Value)));
        return list;
    }

    private static string FindFirstSheetPath(ZipArchive zip)
    {
        var wbEntry = zip.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("Not a valid .xlsx file.");
        var wb = LoadXml(wbEntry);

        var relId = (string?)wb.Descendants(Main + "sheet").FirstOrDefault()?.Attribute(RelNs + "id");
        var relsEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (relId is not null && relsEntry is not null)
        {
            var rels = LoadXml(relsEntry);
            var target = (string?)rels.Descendants(PkgRel + "Relationship")
                .FirstOrDefault(x => (string?)x.Attribute("Id") == relId)?.Attribute("Target");
            if (!string.IsNullOrEmpty(target))
                return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        }
        return "xl/worksheets/sheet1.xml";
    }

    /// <summary>
    /// Parses one part of the workbook. DTDs are prohibited (no entity expansion) and the size is capped,
    /// because the file comes from the user.
    /// </summary>
    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxXmlCharacters
        };
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader);
    }

    /// <summary>"B7" -> 1 (zero based column index).</summary>
    private static int ColumnIndex(string cellRef)
    {
        var n = 0;
        foreach (var ch in cellRef)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return Math.Max(0, n - 1);
    }
}

/// <summary>The file has more rows than the import limit allows (mapped to HTTP 413).</summary>
public class ImportLimitException : Exception
{
    public int MaxRows { get; }
    public ImportLimitException(int maxRows) : base($"The file has more than {maxRows} rows.") => MaxRows = maxRows;
}
