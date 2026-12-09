namespace RateAnalyser.Api.Auth;

public class AuthIdentity
{
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

/// <summary>
/// The only thing that changes when real sign-in is added. Implement this interface for
/// LDAP / Active Directory or an OpenID Connect provider and switch Auth:Provider in
/// appsettings (see Program.cs). Return null when the credentials are wrong.
/// </summary>
public interface IAuthProvider
{
    Task<AuthIdentity?> ValidateAsync(string username, string password);
}

/// <summary>Prototype provider: accepts any non-empty username and password.</summary>
public class DummyAuthProvider : IAuthProvider
{
    public Task<AuthIdentity?> ValidateAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            return Task.FromResult<AuthIdentity?>(null);
        return Task.FromResult<AuthIdentity?>(new AuthIdentity { UserName = username, DisplayName = username });
    }
}
