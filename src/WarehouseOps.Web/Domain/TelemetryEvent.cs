namespace WarehouseOps.Web.Domain;

/// <summary>One metric reading for one asset (narrow/EAV layout: one row per metric).</summary>
public class TelemetryEvent
{
    public long Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string MetricName { get; set; } = "";
    public decimal MetricValue { get; set; }
    public string Unit { get; set; } = "";
    public string Source { get; set; } = "";
}
