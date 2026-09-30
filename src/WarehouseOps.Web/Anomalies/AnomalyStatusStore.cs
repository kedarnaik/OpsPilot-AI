using System.Collections.Concurrent;

namespace WarehouseOps.Web.Anomalies;

public record ActiveAnomaly(string Metric, string Method, string Severity);

/// <summary>In-memory view of the latest detector run per asset, plus detector availability.</summary>
public class AnomalyStatusStore
{
    private readonly ConcurrentDictionary<string, (IReadOnlyList<ActiveAnomaly> Items, DateTime AtUtc)> _latest = new();
    private long _lastSuccessTicks;
    private volatile string? _lastError;

    public void Record(string equipmentId, IReadOnlyList<ActiveAnomaly> items, DateTime nowUtc)
    {
        _latest[equipmentId] = (items, nowUtc);
        Interlocked.Exchange(ref _lastSuccessTicks, nowUtc.Ticks);
        _lastError = null;
    }

    public void RecordFailure(string error) => _lastError = error;

    public bool DetectorHealthy => _lastError is null && _lastSuccessTicks != 0;
    public string? LastError => _lastError;
    public DateTime? LastSuccessUtc => _lastSuccessTicks == 0 ? null : new DateTime(_lastSuccessTicks, DateTimeKind.Utc);

    /// <summary>"None", "WARNING", "CRITICAL", or "Unavailable" when there is no recent detector result.</summary>
    public string StatusFor(string equipmentId, DateTime nowUtc, TimeSpan maxAge)
    {
        if (!_latest.TryGetValue(equipmentId, out var e) || nowUtc - e.AtUtc > maxAge) return "Unavailable";
        if (e.Items.Count == 0) return "None";
        return e.Items.Any(i => i.Severity == "CRITICAL") ? "CRITICAL" : "WARNING";
    }

    public IReadOnlyList<ActiveAnomaly> ActiveFor(string equipmentId, DateTime nowUtc, TimeSpan maxAge) =>
        _latest.TryGetValue(equipmentId, out var e) && nowUtc - e.AtUtc <= maxAge ? e.Items : [];
}
