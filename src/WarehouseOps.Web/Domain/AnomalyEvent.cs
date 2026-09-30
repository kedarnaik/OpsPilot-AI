namespace WarehouseOps.Web.Domain;

/// <summary>A persisted detection result. Append-only; evidence is the referenced telemetry row.</summary>
public class AnomalyEvent
{
    public long Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }

    /// <summary>Supporting telemetry row (the reading of <see cref="MetricName"/> that triggered the result).</summary>
    public long? TelemetryEventId { get; set; }
    public TelemetryEvent? TelemetryEvent { get; set; }

    /// <summary>threshold | repeated-delay | rolling-baseline.</summary>
    public string DetectionMethod { get; set; } = "";
    public string MetricName { get; set; } = "";
    public decimal ObservedValue { get; set; }

    /// <summary>The threshold (threshold, repeated-delay) or the rolling mean (rolling-baseline) that was compared against.</summary>
    public decimal? BaselineValue { get; set; }
    public string Severity { get; set; } = "";
    public string Explanation { get; set; } = "";
    public DateTime DetectedAtUtc { get; set; }
}
