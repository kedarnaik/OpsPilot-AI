namespace WarehouseOps.Web.Telemetry;

public static class TelemetrySources
{
    public const string Synthetic = "synthetic-telemetry";
    public const string OpenTcs = "opentcs";
}

/// <summary>Ingest contract. Numeric fields are nullable so that missing values can be rejected explicitly.</summary>
public record TelemetryReading(
    string? EquipmentId,
    DateTimeOffset? TimestampUtc,
    string? Source,
    decimal? MotorTemperatureC,
    decimal? BatteryPercent,
    decimal? VibrationIndex,
    decimal? TaskDurationSeconds,
    decimal? StopRetryCount,
    string? OperationalStatus);
