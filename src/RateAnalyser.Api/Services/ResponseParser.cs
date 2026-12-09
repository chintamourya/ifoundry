using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

public class RatingException : Exception
{
    public string? RawResponse { get; }
    public RatingException(string message, string? rawResponse = null) : base(message) => RawResponse = rawResponse;
}

/// <summary>
/// Reads the premium and the "other configured values" out of the rating response using XPath
/// expressions stored per plan (dbo.ProductPlan.PremiumXPath and dbo.PlanResultField).
/// Namespaces are stripped first so simple XPaths like //Premium work against any response.
/// </summary>
public class ResponseParser
{
    // Plain numbers only: optional sign, thousands separators, decimal point. NumberStyles.Any would also accept
    // "(100)" as -100, "100-" as -100 and "1e3" as 1000.
    private const NumberStyles PremiumStyles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands;

    public (decimal Premium, List<ResultValueDto> Values) Parse(string xml, string premiumXPath, IEnumerable<ResultFieldRow> fields)
    {
        var doc = Load(xml);

        var premiumText = Eval(doc, premiumXPath);
        if (premiumText is null)
            throw new RatingException($"Premium not found in the rating response (XPath {premiumXPath}).", xml);
        if (!decimal.TryParse(premiumText.Trim(), PremiumStyles, CultureInfo.InvariantCulture, out var premium))
            throw new RatingException($"Premium value '{premiumText}' is not a number.", xml);

        var values = new List<ResultValueDto>();
        foreach (var f in fields)
        {
            var v = Eval(doc, f.XPath);
            values.Add(new ResultValueDto { Label = f.Label, Value = v?.Trim() ?? "" });
        }
        return (premium, values);
    }

    private static XDocument Load(string xml)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var sr = new StringReader(xml);
            using var reader = XmlReader.Create(sr, settings);
            var doc = XDocument.Load(reader);

            foreach (var e in doc.Descendants().ToList())
            {
                e.Name = e.Name.LocalName;
                e.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();
            }
            return doc;
        }
        catch (XmlException ex)
        {
            throw new RatingException("The rating service did not return valid XML: " + ex.Message, xml);
        }
    }

    private static string? Eval(XDocument doc, string xpath)
    {
        object? result;
        try { result = doc.XPathEvaluate(xpath); }
        catch (XPathException ex) { throw new RatingException($"Invalid XPath '{xpath}': {ex.Message}"); }

        switch (result)
        {
            case IEnumerable<object> seq:
                var first = seq.FirstOrDefault();
                return first switch
                {
                    null => null,
                    XElement e => e.Value,
                    XAttribute a => a.Value,
                    XText t => t.Value,
                    _ => first.ToString()
                };
            case string s: return s;
            case double d: return d.ToString(CultureInfo.InvariantCulture);
            case bool b: return b ? "true" : "false";
            default: return result?.ToString();
        }
    }
}
