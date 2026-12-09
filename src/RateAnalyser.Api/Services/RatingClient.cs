using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

public interface IRatingClient
{
    /// <summary>"Mock" or "Http" - stored with every analysis run.</summary>
    string Source { get; }
    Task<string> RateAsync(string requestXml, CancellationToken ct);
}

/// <summary>POSTs the XML to Rating:BaseUrl + Rating:Path. Point BaseUrl at Apigee or straight at iFoundry.</summary>
public class HttpRatingClient : IRatingClient
{
    private readonly IHttpClientFactory _factory;
    private readonly RatingOptions _opt;
    private readonly ILogger<HttpRatingClient> _log;

    public HttpRatingClient(IHttpClientFactory factory, IOptions<RatingOptions> opt, ILogger<HttpRatingClient> log)
    {
        _factory = factory;
        _opt = opt.Value;
        _log = log;
    }

    public string Source => "Http";

    public async Task<string> RateAsync(string requestXml, CancellationToken ct)
    {
        // Configuration problems are RatingExceptions too, so the run is saved as Failed and the API answers 502
        // with the analysis id (as the guide describes) instead of an unlogged 500.
        if (string.IsNullOrWhiteSpace(_opt.BaseUrl))
            throw new RatingException("The rating service is not configured (Rating:BaseUrl is empty).");

        // An empty Path means "BaseUrl is already the full endpoint": no trailing slash is added.
        var url = string.IsNullOrWhiteSpace(_opt.Path)
            ? _opt.BaseUrl.Trim()
            : _opt.BaseUrl.Trim().TrimEnd('/') + "/" + _opt.Path.Trim().TrimStart('/');
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new RatingException("The rating service URL (Rating:BaseUrl + Rating:Path) is not a valid http(s) address.");

        var client = _factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, _opt.TimeoutSeconds));

        using var req = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(requestXml, Encoding.UTF8, "application/xml")
        };
        req.Headers.TryAddWithoutValidation("Accept", "application/xml, text/xml");
        foreach (var h in _opt.Headers)
            req.Headers.TryAddWithoutValidation(h.Key, h.Value);

        try
        {
            using var resp = await client.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                _log.LogWarning("Rating service returned {Status}", (int)resp.StatusCode);
                throw new RatingException($"The rating service returned HTTP {(int)resp.StatusCode}.", body);
            }
            return body;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;   // the caller went away: not a rating-service timeout
        }
        catch (OperationCanceledException)
        {
            throw new RatingException($"The rating service did not answer within {_opt.TimeoutSeconds} seconds.");
        }
        catch (HttpRequestException ex)
        {
            throw new RatingException("The rating service could not be reached: " + ex.Message);
        }
    }
}

/// <summary>
/// Development stand-in. Returns a deterministic fake response so the whole UI flow can be tested
/// without iFoundry. Premium = fixed pseudo-random function of the request, NOT a real rate.
/// </summary>
public class MockRatingClient : IRatingClient
{
    public string Source => "Mock";

    public Task<string> RateAsync(string requestXml, CancellationToken ct)
    {
        // FNV-1a: stable across processes (string.GetHashCode is randomised per process).
        uint h = 2166136261;
        foreach (var b in Encoding.UTF8.GetBytes(requestXml)) { h ^= b; h *= 16777619; }

        var premium = 800m + (h % 120000) / 100m;
        var basePremium = Math.Round(premium / 1.15m, 2);
        var vat = Math.Round(premium - basePremium, 2);

        var xml = new XDocument(new XElement("RatingResponse",
            new XElement("Premium", premium.ToString("0.00", CultureInfo.InvariantCulture)),
            new XElement("BasePremium", basePremium.ToString("0.00", CultureInfo.InvariantCulture)),
            new XElement("Vat", vat.ToString("0.00", CultureInfo.InvariantCulture)))).ToString();
        return Task.FromResult(xml);
    }
}
