using System.Text.Json;
using Microsoft.Extensions.Options;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Export;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

public class MasterDataService
{
    private readonly Repository _repo;
    private readonly AppOptions _app;

    public MasterDataService(Repository repo, IOptions<AppOptions> app)
    {
        _repo = repo;
        _app = app.Value;
    }

    public async Task<PlanInfo> RequirePlanAsync(string product, string plan) =>
        await _repo.GetPlanAsync(product, plan)
        ?? throw new ApiException(404, $"Plan '{plan}' was not found for product '{product}'.");

    /// <summary>Master data page: all tables of the plan plus the "Validated" badge state.</summary>
    public async Task<MasterDataResponse> GetAsync(string product, string plan)
    {
        var p = await RequirePlanAsync(product, plan);
        return new MasterDataResponse
        {
            Tables = await _repo.GetPlanMasterTablesAsync(p.PlanId),
            Validation = await _repo.GetValidationStatusAsync(p.ProductId)
        };
    }

    public async Task<MasterRowDto> AddRowAsync(string product, string tableCode, RowRequest req, string user)
    {
        var (prod, table, cols) = await ResolveTableAsync(product, tableCode);
        var values = Normalize(req.Values, cols);
        var id = await _repo.InsertRowAsync(table.MasterTableId, prod.ProductId, JsonSerializer.Serialize(values), user);
        return new MasterRowDto { Id = id, Values = values };
    }

    public async Task<MasterRowDto> UpdateRowAsync(string product, string tableCode, long rowId, RowRequest req, string user)
    {
        var (prod, table, cols) = await ResolveTableAsync(product, tableCode);
        var values = Normalize(req.Values, cols);
        var ok = await _repo.UpdateRowAsync(table.MasterTableId, prod.ProductId, rowId, JsonSerializer.Serialize(values), user);
        if (!ok) throw new ApiException(404, $"Row {rowId} was not found in '{tableCode}'.");
        return new MasterRowDto { Id = rowId, Values = values };
    }

    public async Task DeleteRowAsync(string product, string tableCode, long rowId)
    {
        var (prod, table, _) = await ResolveTableAsync(product, tableCode);
        var ok = await _repo.DeleteRowAsync(table.MasterTableId, prod.ProductId, rowId);
        if (!ok) throw new ApiException(404, $"Row {rowId} was not found in '{tableCode}'.");
    }

    /// <summary>Validate every master table of the product and store the result (the "Validated" badge).</summary>
    public async Task<ValidationResultDto> ValidateAsync(string product, string plan, string user)
    {
        var p = await RequirePlanAsync(product, plan);
        var tables = await _repo.GetProductMasterTablesAsync(p.ProductId);
        var (issues, truncated) = MasterDataValidator.Validate(tables);
        await _repo.SaveValidationAsync(p.ProductId, issues.Count == 0, user);
        return new ValidationResultDto
        {
            IsValid = issues.Count == 0,
            ValidatedUtc = DateTime.UtcNow,
            Issues = issues,
            IssuesTruncated = truncated
        };
    }

    /// <summary>Import rows from .csv or .xlsx. Header names are matched to column labels or codes.</summary>
    public async Task<ImportResultDto> ImportAsync(string product, string tableCode, Stream file, string fileName, string mode, string user)
    {
        var replace = mode.Equals("replace", StringComparison.OrdinalIgnoreCase);
        if (!replace && !mode.Equals("append", StringComparison.OrdinalIgnoreCase))
            throw new ApiException(400, "mode must be 'append' or 'replace'.");

        var (prod, table, cols) = await ResolveTableAsync(product, tableCode);

        // header row + MaxImportRows data rows; the readers stop early so a hostile file cannot fill memory first
        var maxRows = _app.MaxImportRows + 1;
        List<List<string>> sheet;
        try
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            sheet = ext switch
            {
                ".csv" => CsvReader.Read(file, maxRows),
                ".xlsx" => XlsxReader.ReadFirstSheet(file, maxRows),
                _ => throw new ApiException(400, "Only .csv and .xlsx files can be imported.")
            };
        }
        catch (ImportLimitException) { throw new ApiException(413, $"The file has more than {_app.MaxImportRows} rows; the limit is {_app.MaxImportRows}."); }
        catch (InvalidDataException ex) { throw new ApiException(400, "The file could not be read: " + ex.Message); }
        catch (System.Xml.XmlException ex) { throw new ApiException(400, "The file could not be read: " + ex.Message); }

        if (sheet.Count < 2) throw new ApiException(400, "The file needs a header row and at least one data row.");

        // map header -> column code
        var header = sheet[0];
        var map = new Dictionary<int, string>();
        var result = new ImportResultDto { Mode = replace ? "replace" : "append" };
        for (var i = 0; i < header.Count; i++)
        {
            var h = TextUtil.Normalize(header[i]);
            if (h.Length == 0) continue;
            var col = cols.FirstOrDefault(c => TextUtil.Normalize(c.Label) == h || TextUtil.Normalize(c.Code) == h);
            if (col is null) result.Warnings.Add($"Column '{header[i].Trim()}' is not part of this table and was ignored.");
            else if (!map.ContainsValue(col.Code)) map[i] = col.Code;
        }
        if (map.Count == 0)
            throw new ApiException(400, "None of the file's column headers match this table. Expected: " + string.Join(", ", cols.Select(c => c.Label)));
        foreach (var c in cols.Where(c => !map.ContainsValue(c.Code)))
            result.Warnings.Add($"Column '{c.Label}' was not found in the file; it will be empty.");

        var dataRows = sheet.Skip(1).ToList();
        if (dataRows.Count > _app.MaxImportRows)
            throw new ApiException(413, $"The file has {dataRows.Count} rows; the limit is {_app.MaxImportRows}.");

        var jsons = new List<string>();
        foreach (var r in dataRows)
        {
            var values = cols.ToDictionary(c => c.Code, _ => "");
            foreach (var (index, code) in map)
                if (index < r.Count) values[code] = (r[index] ?? "").Trim();
            if (values.Values.All(v => v.Length == 0)) { result.Skipped++; continue; }
            jsons.Add(JsonSerializer.Serialize(values));
        }

        // Without this, mode=replace with a file of only blank rows would silently empty the table.
        if (jsons.Count == 0)
            throw new ApiException(400, "The file has no data rows with values; nothing was imported.");

        await _repo.BulkInsertRowsAsync(table.MasterTableId, prod.ProductId, jsons, replace, user);
        result.Imported = jsons.Count;
        return result;
    }

    private async Task<(ProductRow Product, MasterTableRow Table, List<MasterColumnDto> Columns)> ResolveTableAsync(string product, string tableCode)
    {
        var prod = await _repo.GetProductAsync(product) ?? throw new ApiException(404, $"Product '{product}' was not found.");
        var t = await _repo.GetMasterTableAsync(prod.ProductId, tableCode)
                ?? throw new ApiException(404, $"Master table '{tableCode}' was not found for product '{product}'.");
        return (prod, t.Table, t.Columns);
    }

    /// <summary>Keep only known columns, trim values, reject unknown keys and empty rows.</summary>
    private static Dictionary<string, string> Normalize(Dictionary<string, string?> input, List<MasterColumnDto> cols)
    {
        var known = cols.Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = input.Keys.Where(k => !known.Contains(k)).ToList();
        if (unknown.Count > 0)
            throw new ApiException(400, "Unknown column(s): " + string.Join(", ", unknown) + ". Expected: " + string.Join(", ", cols.Select(c => c.Code)));

        var result = new Dictionary<string, string>();
        foreach (var c in cols)
        {
            var match = input.FirstOrDefault(kv => string.Equals(kv.Key, c.Code, StringComparison.OrdinalIgnoreCase));
            result[c.Code] = (match.Value ?? "").Trim();
        }
        if (result.Values.All(v => v.Length == 0)) throw new ApiException(400, "The row is empty.");
        return result;
    }
}
