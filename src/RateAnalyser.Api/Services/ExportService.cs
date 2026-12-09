using System.Globalization;
using RateAnalyser.Api.Common;
using RateAnalyser.Api.Export;
using RateAnalyser.Api.Models;

namespace RateAnalyser.Api.Services;

/// <summary>Builds the Excel and PDF files behind the result page's Export buttons.</summary>
public class ExportService
{
    public (byte[] Bytes, string FileName) Excel(AnalysisResultDto r)
    {
        var x = new XlsxWriter("Analysis", 30, 40);
        x.AddRow(XlsxCell.T("RateAnalyser - Analysis result", bold: true));
        x.AddBlankRow();
        x.AddRow(XlsxCell.T("Product", true), XlsxCell.T(r.Product.Name));
        x.AddRow(XlsxCell.T("Plan", true), XlsxCell.T(r.Plan.Name));
        x.AddRow(XlsxCell.T("Analysed by", true), XlsxCell.T(r.UserName));
        x.AddRow(XlsxCell.T("Date (UTC)", true), XlsxCell.T(r.CreatedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        x.AddRow(XlsxCell.T("Analysis ID", true), XlsxCell.T(r.Id.ToString()));
        x.AddBlankRow();
        x.AddRow(XlsxCell.T("Selected factors", true));
        x.AddRow(XlsxCell.T("Factor", true), XlsxCell.T("Value", true));
        foreach (var f in r.SelectedFactors) x.AddRow(XlsxCell.T(f.Label), XlsxCell.T(f.Value));
        x.AddBlankRow();
        x.AddRow(XlsxCell.T($"Premium ({r.Currency})", true), r.Premium is { } p ? XlsxCell.N(p, true) : XlsxCell.T(""));
        x.AddBlankRow();
        x.AddRow(XlsxCell.T("Other configured values", true));
        x.AddRow(XlsxCell.T("Value", true), XlsxCell.T("Result", true));
        foreach (var v in r.OtherValues) x.AddRow(XlsxCell.T(v.Label), XlsxCell.T(v.Value));
        return (x.Build(), FileName(r, "xlsx"));
    }

    public (byte[] Bytes, string FileName) Pdf(AnalysisResultDto r)
    {
        var pdf = new SimplePdf();
        pdf.Title("RateAnalyser - Analysis result");
        pdf.Line($"{r.Product.Name} / {r.Plan.Name}");
        pdf.Line($"Analysed by {r.UserName} on {r.CreatedUtc:yyyy-MM-dd HH:mm} UTC");
        pdf.Line($"Analysis ID {r.Id}", 8);
        if (r.Source == "Mock") pdf.Line("Test data: produced by the built-in mock rating service, not iFoundry.", 9);

        pdf.Section("Selected factors");
        pdf.Row("Factor", "Value", header: true);
        foreach (var f in r.SelectedFactors) pdf.Row(f.Label, f.Value);

        pdf.Space(10);
        pdf.BigValue($"Premium ({r.Currency})", r.Premium is { } p ? p.ToString("N2", CultureInfo.InvariantCulture) : "-");

        pdf.Section("Other configured values");
        pdf.Row("Value", "Result", header: true);
        foreach (var v in r.OtherValues) pdf.Row(v.Label, v.Value);

        return (pdf.Build(), FileName(r, "pdf"));
    }

    private static string FileName(AnalysisResultDto r, string ext) =>
        $"RateAnalysis_{TextUtil.SafeFileName(r.Product.Code)}_{TextUtil.SafeFileName(r.Plan.Code)}_{r.CreatedUtc:yyyyMMdd_HHmm}.{ext}";
}
