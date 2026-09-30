namespace WarehouseOps.Web.Telemetry;

public record DataSourceInfo(string Kind, string Label, bool IsLive);

/// <summary>Classifies a source marker so the UI never shows synthetic or demo data as live openTCS data.</summary>
public static class DataSourceClassifier
{
    public static DataSourceInfo Classify(string? source) => source?.Trim().ToLowerInvariant() switch
    {
        "opentcs" => new("opentcs", "openTCS (live)", true),
        "synthetic-telemetry" => new("synthetic", "Synthetic (simulated)", false),
        "demo-adapter" => new("demo", "DEMO (simulated transport)", false),
        _ => new("unknown", "Unknown source", false)
    };
}
