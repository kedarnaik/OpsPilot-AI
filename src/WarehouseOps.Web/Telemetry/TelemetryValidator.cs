using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Telemetry;

public static class TelemetryValidator
{
    // Plausibility ranges for rejecting garbage input. These are NOT alarm thresholds.
    public static readonly IReadOnlyDictionary<string, (decimal Min, decimal Max)> Ranges =
        new Dictionary<string, (decimal, decimal)>
        {
            [Metrics.MotorTemperatureC] = (-20m, 200m),
            [Metrics.BatteryPercent] = (0m, 100m),
            [Metrics.VibrationIndex] = (0m, 10m),
            [Metrics.TaskDurationSeconds] = (0m, 86_400m),
            [Metrics.StopRetryCount] = (0m, 1_000m)
        };

    public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    public static bool TryParseStatus(string? s, out OperationalStatus status)
    {
        status = default;
        return s is not null && Enum.TryParse(s, ignoreCase: true, out status)
            && status is OperationalStatus.Normal or OperationalStatus.Warning or OperationalStatus.Fault;
    }

    public static IReadOnlyList<string> Validate(TelemetryReading? r, DateTimeOffset now)
    {
        var errors = new List<string>();
        if (r is null) return ["Request body is required."];

        if (string.IsNullOrWhiteSpace(r.EquipmentId)) errors.Add("equipmentId is required.");
        else if (r.EquipmentId.Length > 64) errors.Add("equipmentId must be at most 64 characters.");

        if (r.TimestampUtc is null) errors.Add("timestampUtc is required.");
        else
        {
            if (r.TimestampUtc.Value.Offset != TimeSpan.Zero) errors.Add("timestampUtc must be UTC (offset Z).");
            if (r.TimestampUtc.Value > now + MaxFutureSkew) errors.Add("timestampUtc is in the future.");
            if (r.TimestampUtc.Value < now - MaxAge) errors.Add("timestampUtc is older than the accepted window (24 h).");
        }

        if (string.IsNullOrWhiteSpace(r.Source)) errors.Add("source is required.");
        else if (r.Source.Length > 64) errors.Add("source must be at most 64 characters.");

        Check(errors, Metrics.MotorTemperatureC, r.MotorTemperatureC);
        Check(errors, Metrics.BatteryPercent, r.BatteryPercent);
        Check(errors, Metrics.VibrationIndex, r.VibrationIndex);
        Check(errors, Metrics.TaskDurationSeconds, r.TaskDurationSeconds);
        Check(errors, Metrics.StopRetryCount, r.StopRetryCount);
        if (r.StopRetryCount is { } c && c != decimal.Truncate(c)) errors.Add("stopRetryCount must be a whole number.");

        if (!TryParseStatus(r.OperationalStatus, out _)) errors.Add("operationalStatus must be NORMAL, WARNING or FAULT.");
        return errors;
    }

    private static void Check(List<string> errors, string name, decimal? value)
    {
        if (value is null) { errors.Add($"{name} is required."); return; }
        var (min, max) = Ranges[name];
        if (value < min || value > max) errors.Add($"{name} must be between {min} and {max}.");
    }
}
