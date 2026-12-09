using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using RateAnalyser.Api.Data;

namespace RateAnalyser.Api.Auth;

public static class TokenHasher
{
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}

/// <summary>
/// Reads "Authorization: Bearer {token}", hashes it and looks the hash up in dbo.UserSession.
/// Sessions live in SQL so they survive IIS app-pool recycles and work across several servers.
/// </summary>
public class SessionAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Session";
    private readonly Repository _repo;

    public SessionAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        Repository repo) : base(options, logger, encoder)
    {
        _repo = repo;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var token = header[prefix.Length..].Trim();
        if (token.Length == 0) return AuthenticateResult.NoResult();

        var session = await _repo.GetSessionAsync(TokenHasher.Hash(token));
        if (session is null) return AuthenticateResult.Fail("Invalid or expired token.");

        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, session.UserName),
            new Claim("display_name", session.DisplayName)
        }, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
