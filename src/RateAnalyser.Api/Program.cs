using Microsoft.AspNetCore.Authentication;
using RateAnalyser.Api.Auth;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Endpoints;
using RateAnalyser.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// ---- configuration ----
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection("App"));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection("Auth"));
builder.Services.Configure<RatingOptions>(builder.Configuration.GetSection("Rating"));

// ---- services ----
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddHttpClient();

builder.Services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
builder.Services.AddSingleton<Repository>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<MasterDataService>();
builder.Services.AddSingleton<AnalysisService>();
builder.Services.AddSingleton<ExportService>();
builder.Services.AddSingleton<XmlRequestBuilder>();
builder.Services.AddSingleton<ResponseParser>();

// Sign-in provider: swap here when real LDAP / OIDC sign-in is added.
var authProvider = builder.Configuration["Auth:Provider"] ?? "Dummy";
switch (authProvider.ToLowerInvariant())
{
    case "dummy":
        builder.Services.AddSingleton<IAuthProvider, DummyAuthProvider>();
        break;
    default:
        throw new InvalidOperationException(
            $"Auth:Provider '{authProvider}' is not implemented. Implement IAuthProvider and register it here.");
}

// Rating client: Mock (built-in) or Http (Apigee / iFoundry).
var ratingMode = builder.Configuration["Rating:Mode"] ?? "Mock";
if (ratingMode.Equals("Http", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IRatingClient, HttpRatingClient>();
else
    builder.Services.AddSingleton<IRatingClient, MockRatingClient>();

// Bearer-token sessions stored in SQL.
builder.Services.AddAuthentication(SessionAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthHandler>(SessionAuthHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();

// CORS only when the UI is served from another origin.
var origins = builder.Configuration.GetSection("App:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
if (origins.Length > 0)
    builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// ---- pipeline ----
app.UseExceptionHandler();
app.UseMiddleware<ApiExceptionMiddleware>();
if (origins.Length > 0) app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("App:ExposeOpenApi"))
    app.MapOpenApi();

app.MapGet("/api-info", () => Results.Ok(new { application = "iFoundry RateAnalyser API", status = "Running", health = "/health", liveness = "/live" })).AllowAnonymous();
app.MapGet("/live", () => Results.Ok(new { status = "Running" })).AllowAnonymous();

app.MapGet("/health", async (Repository repo) =>
{
    try
    {
        await repo.PingAsync();
        return Results.Ok(new { status = "Healthy" });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database health check failed");
        return Results.Json(new { status = "Unhealthy" }, statusCode: 503);
    }
}).AllowAnonymous();

app.MapApi();

if (authProvider.Equals("dummy", StringComparison.OrdinalIgnoreCase))
    app.Logger.LogWarning("Auth:Provider is 'Dummy': ANY username and password is accepted. Do not expose this API beyond a trusted network.");
if (ratingMode.Equals("Mock", StringComparison.OrdinalIgnoreCase))
    app.Logger.LogWarning("Rating:Mode is 'Mock': premiums are fake test values, not iFoundry rates.");

app.Run();
