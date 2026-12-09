using System.Xml.Linq;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

/// <summary>
/// Builds the XML sent to the rating service. The shape matches the "Request preview (XML)" panel
/// in the UI: root element, Product, Plan, then one element per factor in sort order.
/// To match the real iFoundry GetRate contract, change this one class.
/// </summary>
public class XmlRequestBuilder
{
    public const string Placeholder = "[value]";

    public string Build(PlanInfo plan, IReadOnlyList<FactorRow> factors, IReadOnlyDictionary<string, string?> values, bool usePlaceholders)
    {
        var root = new XElement(plan.RequestRootElement,
            new XElement("Product", plan.ProductCode),
            new XElement("Plan", plan.PlanCode));

        foreach (var f in factors)
        {
            values.TryGetValue(f.Code, out var v);
            var text = string.IsNullOrWhiteSpace(v) ? (usePlaceholders ? Placeholder : "") : v.Trim();
            root.Add(new XElement(f.XmlElement, text));
        }
        return new XDocument(root).ToString();   // indented, no XML declaration
    }
}
