using Microsoft.AspNetCore.Authentication;
using RateAnalyser.Api.Auth;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Endpoints;
using RateAnalyser.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// ---- configuration ----
builder.Services.Configure<AppOptions>(
    builder.Configuration.GetSection("App"));

builder.Services.Configure<AuthOptions>(
    builder.Configuration.GetSection("Auth"));

builder.Services.Configure<RatingOptions>(
    builder.Configuration.GetSection("Rating"));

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

// ---- authentication provider ----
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

// ---- rating client ----
var ratingMode = builder.Configuration["Rating:Mode"] ?? "Mock";

if (ratingMode.Equals("Http", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IRatingClient, HttpRatingClient>();
else
    builder.Services.AddSingleton<IRatingClient, MockRatingClient>();

// ---- authentication and authorization ----
builder.Services.AddAuthentication(SessionAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthHandler>(
        SessionAuthHandler.SchemeName, _ => { });

builder.Services.AddAuthorization();

// ---- CORS ----
var origins = builder.Configuration
    .GetSection("App:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

if (origins.Length > 0)
{
    builder.Services.AddCors(o =>
        o.AddDefaultPolicy(p =>
            p.WithOrigins(origins)
                .AllowAnyHeader()
                .AllowAnyMethod()));
}

var app = builder.Build();

// ---- pipeline ----
app.UseExceptionHandler();
app.UseMiddleware<ApiExceptionMiddleware>();

if (origins.Length > 0)
    app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

// ---- OpenAPI ----
if (app.Environment.IsDevelopment() ||
    app.Configuration.GetValue<bool>("App:ExposeOpenApi"))
{
    app.MapOpenApi();
}

// ---- root endpoint ----
app.MapGet("/", () => Results.Ok(new
{
    application = "iFoundry RateAnalyser API",
    status = "Running",
    health = "/health",
    liveness = "/live"
})).AllowAnonymous();

// ---- application liveness ----
app.MapGet("/live", () => Results.Ok(new
{
    status = "Running"
})).AllowAnonymous();

// ---- database health check ----
app.MapGet("/health", async (Repository repo) =>
{
    try
    {
        app.Logger.LogInformation("Starting database health check");

        await repo.PingAsync();

        app.Logger.LogInformation("Database health check successful");

        return Results.Ok(new
        {
            status = "Healthy"
        });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex,
            "Database health check failed. Exception type: {ExceptionType}",
            ex.GetType().FullName);

        return Results.Json(new
        {
            status = "Unhealthy"
        }, statusCode: 503);
    }
}).AllowAnonymous();

// ---- API endpoints ----
app.MapApi();

// ---- startup warnings ----
if (authProvider.Equals("dummy", StringComparison.OrdinalIgnoreCase))
{
    app.Logger.LogWarning(
        "Auth:Provider is 'Dummy': ANY username and password is accepted. Do not expose this API beyond a trusted network.");
}

if (ratingMode.Equals("Mock", StringComparison.OrdinalIgnoreCase))
{
    app.Logger.LogWarning(
        "Rating:Mode is 'Mock': premiums are fake test values, not iFoundry rates.");
}

app.Run();
