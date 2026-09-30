using WarehouseOps.Web.Transport;

namespace WarehouseOps.Web.Dashboard;

public enum TaskBucket { Pending, Active, Completed, Failed, Other }

public record TaskCounts(int Pending, int Active, int Completed, int Failed, int Other);

/// <summary>Pure aggregation helpers (unit-tested). No I/O.</summary>
public static class DashboardAggregator
{
    /// <summary>Telemetry older than this is shown as stale (three missed 5 s cycles).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(15);

    /// <summary>Maps openTCS transport order states (web API v8 enum) to panel buckets.</summary>
    public static TaskBucket Classify(string? state) => state?.ToUpperInvariant() switch
    {
        "RAW" or "ACTIVE" or "DISPATCHABLE" => TaskBucket.Pending,
        "BEING_PROCESSED" => TaskBucket.Active,
        "FINISHED" => TaskBucket.Completed,
        "FAILED" or "UNROUTABLE" => TaskBucket.Failed,
        _ => TaskBucket.Other // WITHDRAWN and anything unrecognised
    };

    public static TaskCounts Count(IEnumerable<TransportOrderSnapshot> orders)
    {
        int p = 0, a = 0, c = 0, f = 0, o = 0;
        foreach (var order in orders)
            switch (Classify(order.State))
            {
                case TaskBucket.Pending: p++; break;
                case TaskBucket.Active: a++; break;
                case TaskBucket.Completed: c++; break;
                case TaskBucket.Failed: f++; break;
                default: o++; break;
            }
        return new TaskCounts(p, a, c, f, o);
    }

    public static bool IsStale(DateTime? lastTelemetryUtc, DateTimeOffset now) =>
        lastTelemetryUtc is null || now.UtcDateTime - lastTelemetryUtc.Value > StaleAfter;

    /// <summary>Equipment is "active" when it is not offline and reporting fresh telemetry.</summary>
    public static int CountActive(IEnumerable<(string Status, DateTime? LastTelemetryUtc)> equipment, DateTimeOffset now) =>
        equipment.Count(e => !string.Equals(e.Status, "Offline", StringComparison.OrdinalIgnoreCase) && !IsStale(e.LastTelemetryUtc, now));
}
