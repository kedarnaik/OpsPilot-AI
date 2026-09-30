namespace WarehouseOps.Web.Anomalies;

public class AnomalyOptions
{
    public const string Section = "Anomaly";
    public bool Enabled { get; set; } = true;
    public string ServiceUrl { get; set; } = "http://127.0.0.1:8000";
    public int TimeoutSeconds { get; set; } = 3;

    /// <summary>An identical (equipment, metric, method) anomaly is persisted at most once per window unless severity escalates.</summary>
    public int SuppressionSeconds { get; set; } = 60;
    public int HistoryReadings { get; set; } = 30;

    /// <summary>Readings older than this (relative to the evaluated reading) are ignored, so a restart never compares against stale history.</summary>
    public int HistoryMaxAgeSeconds { get; set; } = 300;
}

// Wire contract of the Python service (camelCase JSON).
public record EvalReading(decimal? MotorTemperatureC, decimal? BatteryPercent, decimal? VibrationIndex,
    decimal? TaskDurationSeconds, decimal? StopRetryCount);

public record EvalHistoryItem(DateTime? TimestampUtc, decimal? MotorTemperatureC, decimal? BatteryPercent,
    decimal? VibrationIndex, decimal? TaskDurationSeconds, decimal? StopRetryCount);

public record EvalRequest(string EquipmentId, DateTime? TimestampUtc, EvalReading Reading, IReadOnlyList<EvalHistoryItem> History);

public record DetectedAnomaly(string Metric, decimal ObservedValue, string Method, string Severity,
    decimal? ThresholdValue, decimal? BaselineValue, decimal? Deviation, string Explanation);

public record EvalResponse(string EquipmentId, DateTime? TimestampUtc, bool IsAnomaly, List<DetectedAnomaly> Results,
    List<string> EvaluatedMetrics, List<string> SkippedMetrics, string DetectorVersion, string Note);
