using System.Text.Json;
using Microsoft.Extensions.Options;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

public class AnalysisService
{
    private const int MaxOptions = 500;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Repository _repo;
    private readonly XmlRequestBuilder _builder;
    private readonly ResponseParser _parser;
    private readonly IRatingClient _rating;
    private readonly AppOptions _app;
    private readonly RatingOptions _ratingOpt;
    private readonly ILogger<AnalysisService> _log;

    public AnalysisService(Repository repo, XmlRequestBuilder builder, ResponseParser parser, IRatingClient rating,
        IOptions<AppOptions> app, IOptions<RatingOptions> ratingOpt, ILogger<AnalysisService> log)
    {
        _repo = repo;
        _builder = builder;
        _parser = parser;
        _rating = rating;
        _app = app.Value;
        _ratingOpt = ratingOpt.Value;
        _log = log;
    }

    private async Task<PlanInfo> RequirePlanAsync(string product, string plan) =>
        await _repo.GetPlanAsync(product, plan)
        ?? throw new ApiException(404, $"Plan '{plan}' was not found for product '{product}'.");

    // ===================== Factor selection page =====================
    public async Task<PlanDetailDto> GetPlanAsync(string product, string plan)
    {
        var p = await RequirePlanAsync(product, plan);
        return new PlanDetailDto { ProductCode = p.ProductCode, ProductName = p.ProductName, PlanCode = p.PlanCode, PlanName = p.PlanName };
    }

    public async Task<List<FactorDto>> GetFactorsAsync(string product, string plan)
    {
        var p = await RequirePlanAsync(product, plan);
        return (await _repo.GetFactorsAsync(p.PlanId)).Select(f => new FactorDto
        {
            Code = f.Code, Label = f.Label, XmlElement = f.XmlElement, IsRequired = f.IsRequired,
            MasterTable = f.MasterTableCode, MasterColumn = f.MasterColumnCode
        }).ToList();
    }

    /// <summary>
    /// Dropdown values for one factor. Values already chosen for other factors that read from the
    /// same master table narrow the list (pick Toyota and Model Name only offers Toyota models).
    /// </summary>
    public async Task<FactorOptionsResponse> GetOptionsAsync(string product, string plan, string factorCode,
        IReadOnlyDictionary<string, string> selected, string? search)
    {
        var p = await RequirePlanAsync(product, plan);
        var factors = await _repo.GetFactorsAsync(p.PlanId);
        var factor = factors.FirstOrDefault(f => f.Code.Equals(factorCode, StringComparison.OrdinalIgnoreCase))
                     ?? throw new ApiException(404, $"Factor '{factorCode}' was not found for plan '{plan}'.");
        var tables = await _repo.GetPlanMasterTablesAsync(p.PlanId);
        var table = tables.FirstOrDefault(t => t.Code.Equals(factor.MasterTableCode, StringComparison.OrdinalIgnoreCase));

        var response = new FactorOptionsResponse { Factor = factor.Code };
        if (table is null) return response;

        IEnumerable<MasterRowDto> rows = table.Rows;
        foreach (var (code, value) in selected)
        {
            if (code.Equals(factor.Code, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(value)) continue;
            var other = factors.FirstOrDefault(f => f.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (other is null || !other.MasterTableCode.Equals(factor.MasterTableCode, StringComparison.OrdinalIgnoreCase)) continue;
            var oc = other.MasterColumnCode;
            rows = rows.Where(r => string.Equals(Get(r, oc), value.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        var options = rows.Select(r => Get(r, factor.MasterColumnCode))
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v, StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(search))
            options = options.Where(v => v.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                             .OrderBy(v => v, StringComparer.OrdinalIgnoreCase);

        var list = options.Take(MaxOptions + 1).ToList();
        response.Truncated = list.Count > MaxOptions;
        response.Options = list.Take(MaxOptions).ToList();
        return response;
    }

    public async Task<RequestPreviewResponse> PreviewAsync(string product, string plan, FactorValuesRequest req)
    {
        var p = await RequirePlanAsync(product, plan);
        var factors = await _repo.GetFactorsAsync(p.PlanId);
        return new RequestPreviewResponse { Xml = _builder.Build(p, factors, req.Factors, usePlaceholders: true) };
    }

    // ===================== Analyse =====================
    public async Task<AnalysisResultDto> RunAsync(AnalysisRequest req, string user, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(req.Product, req.Plan);
        var factors = await _repo.GetFactorsAsync(plan.PlanId);
        if (factors.Count == 0)
            throw new ApiException(409, $"No factors are configured for plan '{plan.PlanCode}'.");

        if (_app.RequireValidatedMasterData)
        {
            var status = await _repo.GetValidationStatusAsync(plan.ProductId);
            if (!status.IsValid)
                throw new ApiException(409, "Master data has not been validated (or changed since the last validation). Validate it first.");
        }

        var tables = await _repo.GetPlanMasterTablesAsync(plan.PlanId);
        var values = CheckFactors(req.Factors, factors, tables);

        var requestXml = _builder.Build(plan, factors, values.ToDictionary(kv => kv.Key, kv => (string?)kv.Value), usePlaceholders: false);
        var snapshot = factors.Select(f => new SelectedFactorDto { Code = f.Code, Label = f.Label, Value = values[f.Code] }).ToList();

        var run = new AnalysisRunRow
        {
            AnalysisId = Guid.NewGuid(),
            PlanId = plan.PlanId,
            ProductCode = plan.ProductCode, ProductName = plan.ProductName,
            PlanCode = plan.PlanCode, PlanName = plan.PlanName,
            UserName = user,
            Source = _rating.Source,
            RequestXml = requestXml,
            Currency = _ratingOpt.Currency,
            FactorsJson = JsonSerializer.Serialize(snapshot, Json),
            CreatedUtc = DateTime.UtcNow
        };

        var started = DateTime.UtcNow;
        try
        {
            run.ResponseXml = await _rating.RateAsync(requestXml, ct);
            var fields = await _repo.GetResultFieldsAsync(plan.PlanId);
            var (premium, other) = _parser.Parse(run.ResponseXml, plan.PremiumXPath, fields);
            run.Premium = premium;
            run.ResultsJson = JsonSerializer.Serialize(other, Json);
            run.Status = "Succeeded";
            await _repo.SaveRunAsync(run);
            _log.LogInformation("Analysis {Id} succeeded in {Ms} ms", run.AnalysisId, (DateTime.UtcNow - started).TotalMilliseconds);
            return ToResult(run, includeXml: false);
        }
        catch (RatingException ex)
        {
            run.Status = "Failed";
            run.ErrorMessage = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            run.ResponseXml ??= ex.RawResponse;
            await _repo.SaveRunAsync(run);
            _log.LogWarning("Analysis {Id} failed: {Message}", run.AnalysisId, ex.Message);
            throw new ApiException(502, $"{ex.Message} (analysis {run.AnalysisId})");
        }
    }

    /// <summary>Checks required values, that each value exists in master data, and that values drawn from the same table exist together in one row.</summary>
    private static Dictionary<string, string> CheckFactors(Dictionary<string, string?> input, List<FactorRow> factors, List<MasterTableDto> tables)
    {
        var errors = new Dictionary<string, List<string>>();
        void Err(string key, string msg)
        {
            if (!errors.TryGetValue(key, out var l)) errors[key] = l = new List<string>();
            l.Add(msg);
        }

        var known = factors.Select(f => f.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var k in input.Keys.Where(k => !known.Contains(k))) Err(k, "Unknown factor.");

        var values = new Dictionary<string, string>();
        foreach (var f in factors)
        {
            var match = input.FirstOrDefault(kv => string.Equals(kv.Key, f.Code, StringComparison.OrdinalIgnoreCase));
            var v = (match.Value ?? "").Trim();
            values[f.Code] = v;
            if (v.Length == 0 && f.IsRequired) Err(f.Code, $"{f.Label} is required.");
        }

        foreach (var group in factors.GroupBy(f => f.MasterTableCode, StringComparer.OrdinalIgnoreCase))
        {
            var table = tables.FirstOrDefault(t => t.Code.Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            if (table is null) continue;

            var chosen = group.Where(f => values[f.Code].Length > 0).ToList();
            var allExist = true;
            foreach (var f in chosen)
            {
                if (!table.Rows.Any(r => string.Equals(Get(r, f.MasterColumnCode), values[f.Code], StringComparison.OrdinalIgnoreCase)))
                {
                    Err(f.Code, $"'{values[f.Code]}' is not in the {table.Name}.");
                    allExist = false;
                }
            }
            if (allExist && chosen.Count > 1 &&
                !table.Rows.Any(r => chosen.All(f => string.Equals(Get(r, f.MasterColumnCode), values[f.Code], StringComparison.OrdinalIgnoreCase))))
                Err(chosen[0].Code, $"The selected {string.Join(", ", chosen.Select(c => c.Label))} do not exist together in the {table.Name}.");

            // Matching is case-insensitive, but the rating service must receive the master data's own spelling
            // ("toyota" typed by an API client becomes "Toyota"), otherwise a case-sensitive rating table finds nothing.
            if (allExist && chosen.Count > 0)
            {
                var match = table.Rows.FirstOrDefault(r => chosen.All(f => string.Equals(Get(r, f.MasterColumnCode), values[f.Code], StringComparison.OrdinalIgnoreCase)));
                if (match is not null)
                    foreach (var f in chosen) values[f.Code] = Get(match, f.MasterColumnCode);
            }
        }

        if (errors.Count > 0)
            throw new ApiException(400, "One or more factor values are invalid.",
                errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
        return values;
    }

    // ===================== read back =====================
    public async Task<AnalysisResultDto> GetAsync(Guid id, string user, bool includeXml)
    {
        var run = await _repo.GetRunAsync(id);
        if (run is null || !run.UserName.Equals(user, StringComparison.OrdinalIgnoreCase))
            throw new ApiException(404, "Analysis not found.");
        return ToResult(run, includeXml);
    }

    public async Task<List<AnalysisSummaryDto>> ListAsync(string user, string? product, string? plan, int top)
    {
        top = Math.Clamp(top, 1, 200);
        var rows = await _repo.ListRunsAsync(user, product, plan, top);
        return rows.Select(r => new AnalysisSummaryDto
        {
            Id = r.AnalysisId, CreatedUtc = DateTime.SpecifyKind(r.CreatedUtc, DateTimeKind.Utc), Product = r.ProductCode, Plan = r.PlanCode,
            Status = r.Status, Premium = TrimZeros(r.Premium), Currency = r.Currency
        }).ToList();
    }

    private static AnalysisResultDto ToResult(AnalysisRunRow r, bool includeXml) => new()
    {
        Id = r.AnalysisId,
        CreatedUtc = DateTime.SpecifyKind(r.CreatedUtc, DateTimeKind.Utc),
        UserName = r.UserName,
        Status = r.Status,
        Source = r.Source,
        Product = new CodeName { Code = r.ProductCode, Name = r.ProductName },
        Plan = new CodeName { Code = r.PlanCode, Name = r.PlanName },
        SelectedFactors = JsonSerializer.Deserialize<List<SelectedFactorDto>>(r.FactorsJson, Json) ?? new(),
        Premium = TrimZeros(r.Premium),
        Currency = r.Currency,
        OtherValues = string.IsNullOrEmpty(r.ResultsJson)
            ? new()
            : JsonSerializer.Deserialize<List<ResultValueDto>>(r.ResultsJson, Json) ?? new(),
        ErrorMessage = r.ErrorMessage,
        RequestXml = includeXml ? r.RequestXml : null,
        ResponseXml = includeXml ? r.ResponseXml : null
    };

    /// <summary>The column is DECIMAL(18,4), so 1184.83 comes back as 1184.8300. Drop the padding so a reloaded result matches the one returned by Analyse.</summary>
    private static decimal? TrimZeros(decimal? d) => d is { } v ? v / 1.0000000000000000000000000000m : null;

    private static string Get(MasterRowDto r, string column) =>
        r.Values.TryGetValue(column, out var v) ? (v ?? "").Trim() : "";
}
