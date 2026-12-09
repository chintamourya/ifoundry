namespace RateAnalyser.Api.Models;

// ---------- Auth ----------
public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public class UserInfo
{
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public class LoginResponse
{
    public string Token { get; set; } = "";
    public DateTime ExpiresUtc { get; set; }
    public UserInfo User { get; set; } = new();
    public string CustomerName { get; set; } = "";
}

// ---------- Catalog ----------
public class PlanDto
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
}

public class ProductDto
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<PlanDto> Plans { get; set; } = new();
}

public class PlanDetailDto
{
    public string ProductCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
}

// ---------- Master data ----------
public class MasterColumnDto
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public bool IsRequired { get; set; }
    public bool IsKey { get; set; }
    public int? MaxLength { get; set; }
    public string? ValidationRegex { get; set; }
}

public class MasterRowDto
{
    public long Id { get; set; }
    public Dictionary<string, string> Values { get; set; } = new();
}

public class MasterTableDto
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<MasterColumnDto> Columns { get; set; } = new();
    public List<MasterRowDto> Rows { get; set; } = new();
}

public class ValidationStatusDto
{
    public bool IsValid { get; set; }
    public DateTime? ValidatedUtc { get; set; }
    public string? ValidatedBy { get; set; }
}

public class MasterDataResponse
{
    public List<MasterTableDto> Tables { get; set; } = new();
    public ValidationStatusDto Validation { get; set; } = new();
}

public class RowRequest
{
    // "values": null in the JSON body must not cause a NullReferenceException (HTTP 500).
    private Dictionary<string, string?> _values = new();
    public Dictionary<string, string?> Values { get => _values; set => _values = value ?? new(); }
}

public class ValidationIssue
{
    public string Table { get; set; } = "";
    public long? RowId { get; set; }
    public string? Column { get; set; }
    public string Message { get; set; } = "";
}

public class ValidationResultDto
{
    public bool IsValid { get; set; }
    public DateTime ValidatedUtc { get; set; }
    public List<ValidationIssue> Issues { get; set; } = new();
    public bool IssuesTruncated { get; set; }
}

public class ImportResultDto
{
    public int Imported { get; set; }
    public int Skipped { get; set; }
    public string Mode { get; set; } = "append";
    public List<string> Warnings { get; set; } = new();
}

// ---------- Factors ----------
public class FactorDto
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string XmlElement { get; set; } = "";
    public bool IsRequired { get; set; }
    public string MasterTable { get; set; } = "";
    public string MasterColumn { get; set; } = "";
}

public class FactorOptionsResponse
{
    public string Factor { get; set; } = "";
    public List<string> Options { get; set; } = new();
    public bool Truncated { get; set; }
}

public class FactorValuesRequest
{
    private Dictionary<string, string?> _factors = new();
    public Dictionary<string, string?> Factors { get => _factors; set => _factors = value ?? new(); }
}

public class RequestPreviewResponse
{
    public string Xml { get; set; } = "";
}

// ---------- Analysis ----------
public class AnalysisRequest
{
    public string Product { get; set; } = "";
    public string Plan { get; set; } = "";
    private Dictionary<string, string?> _factors = new();
    public Dictionary<string, string?> Factors { get => _factors; set => _factors = value ?? new(); }
}

public class SelectedFactorDto
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

public class ResultValueDto
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

public class CodeName
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class AnalysisResultDto
{
    public Guid Id { get; set; }
    public DateTime CreatedUtc { get; set; }
    public string UserName { get; set; } = "";
    public string Status { get; set; } = "";
    public string Source { get; set; } = "";
    public CodeName Product { get; set; } = new();
    public CodeName Plan { get; set; } = new();
    public List<SelectedFactorDto> SelectedFactors { get; set; } = new();
    public decimal? Premium { get; set; }
    public string Currency { get; set; } = "";
    public List<ResultValueDto> OtherValues { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public string? RequestXml { get; set; }
    public string? ResponseXml { get; set; }
}

public class AnalysisSummaryDto
{
    public Guid Id { get; set; }
    public DateTime CreatedUtc { get; set; }
    public string Product { get; set; } = "";
    public string Plan { get; set; } = "";
    public string Status { get; set; } = "";
    public decimal? Premium { get; set; }
    public string Currency { get; set; } = "";
}
