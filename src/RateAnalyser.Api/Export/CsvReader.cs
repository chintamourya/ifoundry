using System.Text;

namespace RateAnalyser.Api.Export;

/// <summary>Small RFC 4180 style CSV reader (quotes, embedded commas/newlines). Detects , ; or tab.</summary>
public static class CsvReader
{
    public static List<List<string>> Read(Stream input, int maxRows = int.MaxValue)
    {
        using var reader = new StreamReader(input, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];

        var delimiter = DetectDelimiter(text);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(ch);
            }
            else if (ch == '"') inQuotes = true;
            else if (ch == delimiter) { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = new List<string>();
                if (rows.Count > maxRows) throw new ImportLimitException(maxRows);
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        if (rows.Count > maxRows) throw new ImportLimitException(maxRows);
        return rows;
    }

    private static char DetectDelimiter(string text)
    {
        var end = text.IndexOfAny(new[] { '\r', '\n' });
        var header = end < 0 ? text : text[..end];
        var best = ',';
        var bestCount = header.Count(c => c == ',');
        foreach (var d in new[] { ';', '\t' })
        {
            var n = header.Count(c => c == d);
            if (n > bestCount) { best = d; bestCount = n; }
        }
        return best;
    }
}
