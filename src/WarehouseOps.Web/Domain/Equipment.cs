namespace WarehouseOps.Web.Domain;

public enum OperationalStatus { Normal = 0, Warning = 1, Fault = 2, Offline = 3 }

public class Equipment
{
    public int Id { get; set; }

    /// <summary>Stable identifier, e.g. "AMR-004". For openTCS vehicles this is the vehicle name.</summary>
    public string ExternalReference { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "AMR";
    public OperationalStatus OperationalStatus { get; set; } = OperationalStatus.Normal;

    /// <summary>Where telemetry for this asset comes from, e.g. "synthetic-telemetry" or "opentcs".</summary>
    public string TelemetrySource { get; set; } = "synthetic-telemetry";
    public DateTime CreatedAtUtc { get; set; }
}
