using Microsoft.Extensions.Options;
using RateAnalyser.Api.Auth;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Data;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

public class AuthService
{
    private readonly IAuthProvider _provider;
    private readonly Repository _repo;
    private readonly AuthOptions _auth;
    private readonly AppOptions _app;

    public AuthService(IAuthProvider provider, Repository repo, IOptions<AuthOptions> auth, IOptions<AppOptions> app)
    {
        _provider = provider;
        _repo = repo;
        _auth = auth.Value;
        _app = app.Value;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrEmpty(req.Password))
            throw new ApiException(400, "Username and password are required.");

        var username = req.Username.Trim();
        if (username.Length > 100)   // dbo.UserSession.UserName is NVARCHAR(100); longer values would fail the insert (HTTP 500)
            throw new ApiException(400, "The username is too long (maximum 100 characters).");

        var identity = await _provider.ValidateAsync(username, req.Password);
        if (identity is null) throw new ApiException(401, "Invalid username or password.");
        if (identity.UserName.Length > 100) throw new ApiException(400, "The username is too long (maximum 100 characters).");
        if (identity.DisplayName.Length > 200) identity.DisplayName = identity.DisplayName[..200];

        var token = TokenHasher.NewToken();
        var expires = DateTime.UtcNow.AddHours(_auth.SessionHours);
        await _repo.CreateSessionAsync(TokenHasher.Hash(token), identity.UserName, identity.DisplayName, expires);
        await _repo.PurgeExpiredSessionsAsync();

        return new LoginResponse
        {
            Token = token,
            ExpiresUtc = expires,
            User = new UserInfo { UserName = identity.UserName, DisplayName = identity.DisplayName },
            CustomerName = _app.CustomerName
        };
    }

    public async Task LogoutAsync(string authorizationHeader)
    {
        const string prefix = "Bearer ";
        if (string.IsNullOrWhiteSpace(authorizationHeader) ||
            !authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
        var token = authorizationHeader[prefix.Length..].Trim();
        if (token.Length > 0) await _repo.DeleteSessionAsync(TokenHasher.Hash(token));
    }
}
