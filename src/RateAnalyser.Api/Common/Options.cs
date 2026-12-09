namespace RateAnalyser.Api.Common;

public class AppOptions
{
    public string CustomerName { get; set; } = "CustomerName";
    public bool RequireValidatedMasterData { get; set; } = true;
    public int MaxImportMb { get; set; } = 5;
    public int MaxImportRows { get; set; } = 5000;
    public bool ExposeOpenApi { get; set; }
    public string[] AllowedOrigins { get; set; } = Array.Empty<string>();
}

public class AuthOptions
{
    /// <summary>Dummy (any credentials accepted). Add "Ldap" or "Oidc" providers later.</summary>
    public string Provider { get; set; } = "Dummy";
    public int SessionHours { get; set; } = 8;
}

public class RatingOptions
{
    /// <summary>Mock (built-in fake response) or Http (POST XML to BaseUrl + Path).</summary>
    public string Mode { get; set; } = "Mock";
    public string BaseUrl { get; set; } = "";
    public string Path { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 30;
    public string Currency { get; set; } = "SAR";
    /// <summary>Extra request headers, for example an Apigee API key header.</summary>
    public Dictionary<string, string> Headers { get; set; } = new();
}
