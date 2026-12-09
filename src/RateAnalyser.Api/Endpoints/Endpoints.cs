using System.Security.Claims;
using Microsoft.Extensions.Options;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Models;
using RateAnalyser.Api.Services;

namespace RateAnalyser.Api.Endpoints;

/// <summary>
/// Every route used by the UI, grouped by screen. All routes need a bearer token
/// except /config and /auth/login.
/// </summary>
public static class Endpoints
{
    private static string UserOf(ClaimsPrincipal u) => u.Identity?.Name ?? "unknown";

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();

        // ---------------- Sign-in screen ----------------
        api.MapGet("/config", (IOptions<AppOptions> appOpt, IOptions<RatingOptions> ratingOpt) =>
            Results.Ok(new
            {
                customerName = appOpt.Value.CustomerName,
                currency = ratingOpt.Value.Currency,
                requireValidatedMasterData = appOpt.Value.RequireValidatedMasterData
            })).AllowAnonymous();

        api.MapPost("/auth/login", async (LoginRequest req, AuthService auth) =>
            Results.Ok(await auth.LoginAsync(req))).AllowAnonymous();

        api.MapPost("/auth/logout", async (HttpContext ctx, AuthService auth) =>
        {
            await auth.LogoutAsync(ctx.Request.Headers.Authorization.ToString());
            return Results.NoContent();
        });

        api.MapGet("/auth/me", (ClaimsPrincipal user, IOptions<AppOptions> appOpt) =>
            Results.Ok(new
            {
                userName = UserOf(user),
                displayName = user.FindFirst("display_name")?.Value ?? UserOf(user),
                customerName = appOpt.Value.CustomerName
            }));

        // ---------------- Products screen / Plan screen ----------------
        api.MapGet("/products", async (Repository repo) => Results.Ok(await repo.GetProductsAsync()));

        api.MapGet("/products/{product}/plans/{plan}", async (string product, string plan, AnalysisService svc) =>
            Results.Ok(await svc.GetPlanAsync(product, plan)));

        // ---------------- Master data screen ----------------
        api.MapGet("/products/{product}/plans/{plan}/master-data",
            async (string product, string plan, MasterDataService svc) => Results.Ok(await svc.GetAsync(product, plan)));

        api.MapPost("/products/{product}/master-tables/{table}/rows",
            async (string product, string table, RowRequest req, ClaimsPrincipal user, MasterDataService svc) =>
            {
                var row = await svc.AddRowAsync(product, table, req, UserOf(user));
                return Results.Created($"/api/v1/products/{product}/master-tables/{table}/rows/{row.Id}", row);
            });

        api.MapPut("/products/{product}/master-tables/{table}/rows/{rowId:long}",
            async (string product, string table, long rowId, RowRequest req, ClaimsPrincipal user, MasterDataService svc) =>
                Results.Ok(await svc.UpdateRowAsync(product, table, rowId, req, UserOf(user))));

        api.MapDelete("/products/{product}/master-tables/{table}/rows/{rowId:long}",
            async (string product, string table, long rowId, MasterDataService svc) =>
            {
                await svc.DeleteRowAsync(product, table, rowId);
                return Results.NoContent();
            });

        api.MapPost("/products/{product}/master-tables/{table}/import",
            async (string product, string table, IFormFile file, string? mode, ClaimsPrincipal user,
                   MasterDataService svc, IOptions<AppOptions> appOpt) =>
            {
                if (file is null || file.Length == 0) throw new ApiException(400, "Choose a file to import.");
                if (file.Length > appOpt.Value.MaxImportMb * 1024L * 1024L)
                    throw new ApiException(413, $"The file is larger than {appOpt.Value.MaxImportMb} MB.");
                await using var stream = file.OpenReadStream();
                return Results.Ok(await svc.ImportAsync(product, table, stream, file.FileName, mode ?? "append", UserOf(user)));
            }).DisableAntiforgery();

        api.MapPost("/products/{product}/plans/{plan}/master-data/validate",
            async (string product, string plan, ClaimsPrincipal user, MasterDataService svc) =>
                Results.Ok(await svc.ValidateAsync(product, plan, UserOf(user))));

        // ---------------- Factor selection screen ----------------
        api.MapGet("/products/{product}/plans/{plan}/factors",
            async (string product, string plan, AnalysisService svc) => Results.Ok(await svc.GetFactorsAsync(product, plan)));

        // Any query key other than "search" is treated as an already-chosen factor value.
        api.MapGet("/products/{product}/plans/{plan}/factors/{factor}/options",
            async (string product, string plan, string factor, HttpRequest req, AnalysisService svc) =>
            {
                // Built by hand: ToDictionary would throw (HTTP 500) for ?makename=a&MakeName=b.
                var selected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var q in req.Query)
                    if (!q.Key.Equals("search", StringComparison.OrdinalIgnoreCase))
                        selected[q.Key] = q.Value.ToString();
                return Results.Ok(await svc.GetOptionsAsync(product, plan, factor, selected, req.Query["search"].ToString()));
            });

        api.MapPost("/products/{product}/plans/{plan}/request-preview",
            async (string product, string plan, FactorValuesRequest req, AnalysisService svc) =>
                Results.Ok(await svc.PreviewAsync(product, plan, req)));

        // ---------------- Analyse + Result screen ----------------
        api.MapPost("/analyses", async (AnalysisRequest req, ClaimsPrincipal user, AnalysisService svc, CancellationToken ct) =>
        {
            var result = await svc.RunAsync(req, UserOf(user), ct);
            return Results.Created($"/api/v1/analyses/{result.Id}", result);
        });

        api.MapGet("/analyses/{id:guid}",
            async (Guid id, bool? includeXml, ClaimsPrincipal user, AnalysisService svc) =>
                Results.Ok(await svc.GetAsync(id, UserOf(user), includeXml ?? false)));

        api.MapGet("/analyses",
            async (string? product, string? plan, int? top, ClaimsPrincipal user, AnalysisService svc) =>
                Results.Ok(await svc.ListAsync(UserOf(user), product, plan, top ?? 50)));

        api.MapGet("/analyses/{id:guid}/export/excel",
            async (Guid id, ClaimsPrincipal user, AnalysisService svc, ExportService export) =>
            {
                var (bytes, name) = export.Excel(await svc.GetAsync(id, UserOf(user), false));
                return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
            });

        api.MapGet("/analyses/{id:guid}/export/pdf",
            async (Guid id, ClaimsPrincipal user, AnalysisService svc, ExportService export) =>
            {
                var (bytes, name) = export.Pdf(await svc.GetAsync(id, UserOf(user), false));
                return Results.File(bytes, "application/pdf", name);
            });
    }
}
