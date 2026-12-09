namespace RateAnalyser.Api.Common;

/// <summary>Thrown by services; the middleware turns it into an RFC 7807 problem response.</summary>
public class ApiException : Exception
{
    public int StatusCode { get; }
    public IDictionary<string, string[]>? Errors { get; }

    public ApiException(int statusCode, string message, IDictionary<string, string[]>? errors = null)
        : base(message)
    {
        StatusCode = statusCode;
        Errors = errors;
    }
}

public class ApiExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ApiExceptionMiddleware> _log;

    public ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (ApiException ex)
        {
            if (ctx.Response.HasStarted) throw;
            if (ex.StatusCode >= 500) _log.LogError(ex, "API error {Status}", ex.StatusCode);

            ctx.Response.Clear();
            IResult result = ex.Errors is { Count: > 0 }
                ? Results.ValidationProblem(ex.Errors, detail: ex.Message, statusCode: ex.StatusCode, title: Title(ex.StatusCode))
                : Results.Problem(detail: ex.Message, statusCode: ex.StatusCode, title: Title(ex.StatusCode));
            await result.ExecuteAsync(ctx);
        }
    }

    private static string Title(int status) => status switch
    {
        400 => "Bad request",
        401 => "Unauthorized",
        404 => "Not found",
        409 => "Conflict",
        413 => "Payload too large",
        502 => "Rating service error",
        _ => "Request failed"
    };
}
