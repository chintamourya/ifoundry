namespace RateAnalyser.Api.Models;

// Plain classes that Dapper fills from SQL result sets (column name = property name).

public class ProductRow
{
    public int ProductId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class PlanListRow
{
    public int ProductId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
}

public class PlanInfo
{
    public int PlanId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
    public string RequestRootElement { get; set; } = "RatingRequest";
    public string PremiumXPath { get; set; } = "//Premium";
}

public class MasterTableRow
{
    public int MasterTableId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class MasterColumnRow
{
    public int MasterTableId { get; set; }
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public bool IsRequired { get; set; }
    public bool IsKey { get; set; }
    public int? MaxLength { get; set; }
    public string? ValidationRegex { get; set; }
}

public class MasterRowRow
{
    public long MasterRowId { get; set; }
    public int MasterTableId { get; set; }
    public string RowJson { get; set; } = "{}";
}

public class FactorRow
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string XmlElement { get; set; } = "";
    public bool IsRequired { get; set; }
    public string MasterTableCode { get; set; } = "";
    public string MasterColumnCode { get; set; } = "";
}

public class ResultFieldRow
{
    public string Label { get; set; } = "";
    public string XPath { get; set; } = "";
}

public class ValidationRow
{
    public bool IsValid { get; set; }
    public DateTime? ValidatedUtc { get; set; }
    public string? ValidatedBy { get; set; }
}

public class SessionRow
{
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public class AnalysisRunRow
{
    public Guid AnalysisId { get; set; }
    public int PlanId { get; set; }
    public string ProductCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
    public string UserName { get; set; } = "";
    public string Status { get; set; } = "";
    public string Source { get; set; } = "";
    public string RequestXml { get; set; } = "";
    public string? ResponseXml { get; set; }
    public decimal? Premium { get; set; }
    public string Currency { get; set; } = "";
    public string FactorsJson { get; set; } = "[]";
    public string? ResultsJson { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedUtc { get; set; }
}

public class AnalysisSummaryRow
{
    public Guid AnalysisId { get; set; }
    public DateTime CreatedUtc { get; set; }
    public string ProductCode { get; set; } = "";
    public string PlanCode { get; set; } = "";
    public string Status { get; set; } = "";
    public decimal? Premium { get; set; }
    public string Currency { get; set; } = "";
}
