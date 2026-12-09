using System.Text.RegularExpressions;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

/// <summary>Rules come from dbo.MasterColumn: IsRequired, IsKey (combined unique key), MaxLength, ValidationRegex.</summary>
public static class MasterDataValidator
{
    public const int MaxIssues = 200;

    public static (List<ValidationIssue> Issues, bool Truncated) Validate(IEnumerable<MasterTableDto> tables)
    {
        var issues = new List<ValidationIssue>();
        var truncated = false;

        void Add(ValidationIssue i)
        {
            if (issues.Count < MaxIssues) issues.Add(i); else truncated = true;
        }

        foreach (var t in tables)
        {
            if (t.Rows.Count == 0)
                Add(new ValidationIssue { Table = t.Name, Message = "The table has no rows." });

            var keyCols = t.Columns.Where(c => c.IsKey).ToList();
            var seen = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in t.Rows)
            {
                foreach (var col in t.Columns)
                {
                    row.Values.TryGetValue(col.Code, out var raw);
                    var v = (raw ?? "").Trim();

                    if (col.IsRequired && v.Length == 0)
                    {
                        Add(new ValidationIssue { Table = t.Name, RowId = row.Id, Column = col.Label, Message = $"{col.Label} is required." });
                        continue;
                    }
                    if (v.Length == 0) continue;

                    if (col.MaxLength is > 0 && v.Length > col.MaxLength)
                        Add(new ValidationIssue { Table = t.Name, RowId = row.Id, Column = col.Label, Message = $"{col.Label} is longer than {col.MaxLength} characters." });

                    if (!string.IsNullOrWhiteSpace(col.ValidationRegex))
                    {
                        try
                        {
                            if (!Regex.IsMatch(v, col.ValidationRegex, RegexOptions.None, TimeSpan.FromSeconds(1)))
                                Add(new ValidationIssue { Table = t.Name, RowId = row.Id, Column = col.Label, Message = $"{col.Label} '{v}' has an invalid format." });
                        }
                        catch (RegexMatchTimeoutException)
                        {
                            Add(new ValidationIssue { Table = t.Name, RowId = row.Id, Column = col.Label, Message = $"The format rule for {col.Label} timed out." });
                        }
                        catch (ArgumentException)
                        {
                            Add(new ValidationIssue { Table = t.Name, Column = col.Label, Message = $"The format rule configured for {col.Label} is not a valid pattern." });
                        }
                    }
                }

                if (keyCols.Count > 0)
                {
                    var key = string.Join("|", keyCols.Select(c => (row.Values.GetValueOrDefault(c.Code) ?? "").Trim()));
                    if (seen.TryGetValue(key, out var firstId))
                        Add(new ValidationIssue
                        {
                            Table = t.Name, RowId = row.Id,
                            Message = $"Duplicate key ({string.Join(", ", keyCols.Select(c => c.Label))}); same as row {firstId}."
                        });
                    else seen[key] = row.Id;
                }
            }
        }
        return (issues, truncated);
    }
}
