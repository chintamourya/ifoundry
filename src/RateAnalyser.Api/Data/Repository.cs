using System.Data.Common;
using System.Text.Json;
using Dapper;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Data;

/// <summary>All SQL lives here. Plain Dapper, parameterised queries only.</summary>
public class Repository
{
    private readonly IDbConnectionFactory _db;

    public Repository(IDbConnectionFactory db) => _db = db;

    // ===================== health =====================
    public async Task PingAsync()
    {
        await using var c = await _db.OpenAsync();
        await c.ExecuteScalarAsync<int>("SELECT 1");
    }

    // ===================== sessions =====================
    public async Task CreateSessionAsync(byte[] tokenHash, string userName, string displayName, DateTime expiresUtc)
    {
        await using var c = await _db.OpenAsync();
        await c.ExecuteAsync(
            @"INSERT INTO dbo.UserSession (TokenHash, UserName, DisplayName, CreatedUtc, ExpiresUtc)
              VALUES (@TokenHash, @UserName, @DisplayName, SYSUTCDATETIME(), @ExpiresUtc)",
            new { TokenHash = tokenHash, UserName = userName, DisplayName = displayName, ExpiresUtc = expiresUtc });
    }

    public async Task<SessionRow?> GetSessionAsync(byte[] tokenHash)
    {
        await using var c = await _db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<SessionRow>(
            @"SELECT UserName, DisplayName FROM dbo.UserSession
              WHERE TokenHash = @TokenHash AND ExpiresUtc > SYSUTCDATETIME()",
            new { TokenHash = tokenHash });
    }

    public async Task DeleteSessionAsync(byte[] tokenHash)
    {
        await using var c = await _db.OpenAsync();
        await c.ExecuteAsync("DELETE FROM dbo.UserSession WHERE TokenHash = @TokenHash", new { TokenHash = tokenHash });
    }

    public async Task PurgeExpiredSessionsAsync()
    {
        await using var c = await _db.OpenAsync();
        await c.ExecuteAsync("DELETE FROM dbo.UserSession WHERE ExpiresUtc <= SYSUTCDATETIME()");
    }

    // ===================== catalog =====================
    public async Task<List<ProductDto>> GetProductsAsync()
    {
        await using var c = await _db.OpenAsync();
        var products = (await c.QueryAsync<ProductRow>(
            "SELECT ProductId, Code, Name FROM dbo.Product WHERE IsActive = 1 ORDER BY SortOrder, Name")).ToList();
        var plans = (await c.QueryAsync<PlanListRow>(
            "SELECT ProductId, Code, Name, Description FROM dbo.ProductPlan WHERE IsActive = 1 ORDER BY SortOrder, Name")).ToList();

        return products.Select(p => new ProductDto
        {
            Code = p.Code,
            Name = p.Name,
            Plans = plans.Where(x => x.ProductId == p.ProductId)
                         .Select(x => new PlanDto { Code = x.Code, Name = x.Name, Description = x.Description })
                         .ToList()
        }).ToList();
    }

    public async Task<PlanInfo?> GetPlanAsync(string productCode, string planCode)
    {
        await using var c = await _db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<PlanInfo>(
            @"SELECT pl.PlanId, pr.ProductId, pr.Code AS ProductCode, pr.Name AS ProductName,
                     pl.Code AS PlanCode, pl.Name AS PlanName, pl.RequestRootElement, pl.PremiumXPath
              FROM dbo.ProductPlan pl
              JOIN dbo.Product pr ON pr.ProductId = pl.ProductId
              WHERE pr.Code = @ProductCode AND pl.Code = @PlanCode AND pr.IsActive = 1 AND pl.IsActive = 1",
            new { ProductCode = productCode, PlanCode = planCode });
    }

    public async Task<ProductRow?> GetProductAsync(string productCode)
    {
        await using var c = await _db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<ProductRow>(
            "SELECT ProductId, Code, Name FROM dbo.Product WHERE Code = @Code AND IsActive = 1",
            new { Code = productCode });
    }

    // ===================== master tables =====================
    public async Task<List<MasterTableDto>> GetPlanMasterTablesAsync(int planId)
    {
        await using var c = await _db.OpenAsync();
        var tables = (await c.QueryAsync<MasterTableRow>(
            @"SELECT mt.MasterTableId, mt.Code, mt.Name
              FROM dbo.MasterTable mt
              JOIN dbo.PlanMasterTable pm ON pm.MasterTableId = mt.MasterTableId
              WHERE pm.PlanId = @PlanId
              ORDER BY pm.SortOrder, mt.Name", new { PlanId = planId })).ToList();
        return await LoadTablesAsync(c, tables);
    }

    public async Task<List<MasterTableDto>> GetProductMasterTablesAsync(int productId)
    {
        await using var c = await _db.OpenAsync();
        var tables = (await c.QueryAsync<MasterTableRow>(
            @"SELECT MasterTableId, Code, Name FROM dbo.MasterTable
              WHERE ProductId = @ProductId ORDER BY SortOrder, Name", new { ProductId = productId })).ToList();
        return await LoadTablesAsync(c, tables);
    }

    public async Task<(MasterTableRow Table, List<MasterColumnDto> Columns)?> GetMasterTableAsync(int productId, string tableCode)
    {
        await using var c = await _db.OpenAsync();
        var table = await c.QuerySingleOrDefaultAsync<MasterTableRow>(
            "SELECT MasterTableId, Code, Name FROM dbo.MasterTable WHERE ProductId = @ProductId AND Code = @Code",
            new { ProductId = productId, Code = tableCode });
        if (table is null) return null;

        var cols = (await c.QueryAsync<MasterColumnRow>(
            @"SELECT MasterTableId, Code, Label, IsRequired, IsKey, MaxLength, ValidationRegex
              FROM dbo.MasterColumn WHERE MasterTableId = @Id ORDER BY SortOrder",
            new { Id = table.MasterTableId })).Select(ToColumnDto).ToList();
        return (table, cols);
    }

    private static MasterColumnDto ToColumnDto(MasterColumnRow x) => new()
    {
        Code = x.Code, Label = x.Label, IsRequired = x.IsRequired, IsKey = x.IsKey,
        MaxLength = x.MaxLength, ValidationRegex = x.ValidationRegex
    };

    private static async Task<List<MasterTableDto>> LoadTablesAsync(DbConnection c, List<MasterTableRow> tables)
    {
        var result = new List<MasterTableDto>();
        if (tables.Count == 0) return result;

        var ids = tables.Select(t => t.MasterTableId).ToArray();
        var cols = (await c.QueryAsync<MasterColumnRow>(
            @"SELECT MasterTableId, Code, Label, IsRequired, IsKey, MaxLength, ValidationRegex
              FROM dbo.MasterColumn WHERE MasterTableId IN @Ids ORDER BY MasterTableId, SortOrder",
            new { Ids = ids })).ToList();
        var rows = (await c.QueryAsync<MasterRowRow>(
            @"SELECT MasterRowId, MasterTableId, RowJson FROM dbo.MasterRow
              WHERE MasterTableId IN @Ids ORDER BY MasterRowId", new { Ids = ids })).ToList();

        foreach (var t in tables)
        {
            var dto = new MasterTableDto
            {
                Code = t.Code,
                Name = t.Name,
                Columns = cols.Where(x => x.MasterTableId == t.MasterTableId).Select(ToColumnDto).ToList()
            };
            foreach (var r in rows.Where(x => x.MasterTableId == t.MasterTableId))
            {
                var values = ParseRowJson(r.RowJson);
                foreach (var col in dto.Columns)
                    if (!values.ContainsKey(col.Code)) values[col.Code] = "";
                dto.Rows.Add(new MasterRowDto { Id = r.MasterRowId, Values = values });
            }
            result.Add(dto);
        }
        return result;
    }

    /// <summary>
    /// Reads a stored row. Rows written by the API are always strings, but rows inserted with SQL scripts may hold
    /// numbers, booleans or nulls; those are read as text instead of failing the whole screen.
    /// </summary>
    internal static Dictionary<string, string> ParseRowJson(string json)
    {
        var result = new Dictionary<string, string>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            result[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.String => p.Value.GetString() ?? "",
                JsonValueKind.Number => p.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                _ => p.Value.GetRawText()
            };
        }
        return result;
    }

    // ===================== master rows =====================
    public async Task<long> InsertRowAsync(int masterTableId, int productId, string rowJson, string user)
    {
        await using var c = await _db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var id = await c.ExecuteScalarAsync<long>(
            @"INSERT INTO dbo.MasterRow (MasterTableId, RowJson, CreatedUtc, CreatedBy)
              OUTPUT INSERTED.MasterRowId
              VALUES (@MasterTableId, @RowJson, SYSUTCDATETIME(), @User)",
            new { MasterTableId = masterTableId, RowJson = rowJson, User = user }, tx);
        await InvalidateValidationAsync(c, tx, productId);
        await tx.CommitAsync();
        return id;
    }

    public async Task<bool> UpdateRowAsync(int masterTableId, int productId, long rowId, string rowJson, string user)
    {
        await using var c = await _db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var n = await c.ExecuteAsync(
            @"UPDATE dbo.MasterRow
              SET RowJson = @RowJson, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @User
              WHERE MasterRowId = @RowId AND MasterTableId = @MasterTableId",
            new { RowJson = rowJson, User = user, RowId = rowId, MasterTableId = masterTableId }, tx);
        if (n > 0) await InvalidateValidationAsync(c, tx, productId);
        await tx.CommitAsync();
        return n > 0;
    }

    public async Task<bool> DeleteRowAsync(int masterTableId, int productId, long rowId)
    {
        await using var c = await _db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var n = await c.ExecuteAsync(
            "DELETE FROM dbo.MasterRow WHERE MasterRowId = @RowId AND MasterTableId = @MasterTableId",
            new { RowId = rowId, MasterTableId = masterTableId }, tx);
        if (n > 0) await InvalidateValidationAsync(c, tx, productId);
        await tx.CommitAsync();
        return n > 0;
    }

    /// <summary>Insert many rows in one transaction; optionally wipe the table first.</summary>
    public async Task BulkInsertRowsAsync(int masterTableId, int productId, IEnumerable<string> rowJsons, bool replace, string user)
    {
        await using var c = await _db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        if (replace)
            await c.ExecuteAsync("DELETE FROM dbo.MasterRow WHERE MasterTableId = @Id", new { Id = masterTableId }, tx);

        var items = rowJsons.Select(j => new { MasterTableId = masterTableId, RowJson = j, User = user }).ToList();
        if (items.Count > 0)
        {
            await c.ExecuteAsync(
                @"INSERT INTO dbo.MasterRow (MasterTableId, RowJson, CreatedUtc, CreatedBy)
                  VALUES (@MasterTableId, @RowJson, SYSUTCDATETIME(), @User)", items, tx);
        }
        await InvalidateValidationAsync(c, tx, productId);
        await tx.CommitAsync();
    }

    // ===================== validation status =====================
    private static Task<int> InvalidateValidationAsync(DbConnection c, DbTransaction tx, int productId) =>
        c.ExecuteAsync("UPDATE dbo.MasterValidation SET IsValid = 0 WHERE ProductId = @ProductId",
            new { ProductId = productId }, tx);

    public async Task<ValidationStatusDto> GetValidationStatusAsync(int productId)
    {
        await using var c = await _db.OpenAsync();
        var row = await c.QuerySingleOrDefaultAsync<ValidationRow>(
            "SELECT IsValid, ValidatedUtc, ValidatedBy FROM dbo.MasterValidation WHERE ProductId = @ProductId",
            new { ProductId = productId });
        return row is null
            ? new ValidationStatusDto { IsValid = false }
            : new ValidationStatusDto { IsValid = row.IsValid, ValidatedUtc = row.ValidatedUtc, ValidatedBy = row.ValidatedBy };
    }

    public async Task SaveValidationAsync(int productId, bool isValid, string user)
    {
        await using var c = await _db.OpenAsync();
        // UPDLOCK + SERIALIZABLE makes the update-or-insert safe when two people press Validate at the same time
        // (otherwise both can reach the INSERT and one fails with a primary key violation).
        await c.ExecuteAsync(
            @"SET XACT_ABORT ON;
              BEGIN TRAN;
              UPDATE dbo.MasterValidation WITH (UPDLOCK, SERIALIZABLE)
                 SET IsValid = @IsValid, ValidatedUtc = SYSUTCDATETIME(), ValidatedBy = @User
               WHERE ProductId = @ProductId;
              IF @@ROWCOUNT = 0
                 INSERT INTO dbo.MasterValidation (ProductId, IsValid, ValidatedUtc, ValidatedBy)
                 VALUES (@ProductId, @IsValid, SYSUTCDATETIME(), @User);
              COMMIT;",
            new { ProductId = productId, IsValid = isValid, User = user });
    }

    // ===================== factors / result fields =====================
    public async Task<List<FactorRow>> GetFactorsAsync(int planId)
    {
        await using var c = await _db.OpenAsync();
        return (await c.QueryAsync<FactorRow>(
            @"SELECT f.Code, f.Label, f.XmlElement, f.IsRequired,
                     mt.Code AS MasterTableCode, f.MasterColumnCode
              FROM dbo.Factor f
              JOIN dbo.MasterTable mt ON mt.MasterTableId = f.MasterTableId
              WHERE f.PlanId = @PlanId
              ORDER BY f.SortOrder, f.Label", new { PlanId = planId })).ToList();
    }

    public async Task<List<ResultFieldRow>> GetResultFieldsAsync(int planId)
    {
        await using var c = await _db.OpenAsync();
        return (await c.QueryAsync<ResultFieldRow>(
            "SELECT Label, XPath FROM dbo.PlanResultField WHERE PlanId = @PlanId ORDER BY SortOrder, Label",
            new { PlanId = planId })).ToList();
    }

    // ===================== analysis runs =====================
    public async Task SaveRunAsync(AnalysisRunRow r)
    {
        await using var c = await _db.OpenAsync();
        await c.ExecuteAsync(
            @"INSERT INTO dbo.AnalysisRun
                (AnalysisId, PlanId, UserName, Status, Source, RequestXml, ResponseXml, Premium, Currency,
                 FactorsJson, ResultsJson, ErrorMessage, CreatedUtc)
              VALUES
                (@AnalysisId, @PlanId, @UserName, @Status, @Source, @RequestXml, @ResponseXml, @Premium, @Currency,
                 @FactorsJson, @ResultsJson, @ErrorMessage, @CreatedUtc)", r);
    }

    public async Task<AnalysisRunRow?> GetRunAsync(Guid id)
    {
        await using var c = await _db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<AnalysisRunRow>(
            @"SELECT a.AnalysisId, a.PlanId, pr.Code AS ProductCode, pr.Name AS ProductName,
                     pl.Code AS PlanCode, pl.Name AS PlanName, a.UserName, a.Status, a.Source,
                     a.RequestXml, a.ResponseXml, a.Premium, a.Currency, a.FactorsJson, a.ResultsJson,
                     a.ErrorMessage, a.CreatedUtc
              FROM dbo.AnalysisRun a
              JOIN dbo.ProductPlan pl ON pl.PlanId = a.PlanId
              JOIN dbo.Product pr ON pr.ProductId = pl.ProductId
              WHERE a.AnalysisId = @Id", new { Id = id });
    }

    public async Task<List<AnalysisSummaryRow>> ListRunsAsync(string userName, string? productCode, string? planCode, int top)
    {
        await using var c = await _db.OpenAsync();
        return (await c.QueryAsync<AnalysisSummaryRow>(
            @"SELECT TOP (@Top) a.AnalysisId, a.CreatedUtc, pr.Code AS ProductCode, pl.Code AS PlanCode,
                     a.Status, a.Premium, a.Currency
              FROM dbo.AnalysisRun a
              JOIN dbo.ProductPlan pl ON pl.PlanId = a.PlanId
              JOIN dbo.Product pr ON pr.ProductId = pl.ProductId
              WHERE a.UserName = @UserName
                AND (@ProductCode IS NULL OR pr.Code = @ProductCode)
                AND (@PlanCode IS NULL OR pl.Code = @PlanCode)
              ORDER BY a.CreatedUtc DESC",
            new { Top = top, UserName = userName, ProductCode = productCode, PlanCode = planCode })).ToList();
    }
}
