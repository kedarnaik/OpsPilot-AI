namespace WarehouseOps.Web.Anomalies;

/// <summary>Pure suppression rule so a persistent condition is not stored every 5 s.</summary>
public static class AnomalyPersistencePolicy
{
    public static int Rank(string severity) => severity.ToUpperInvariant() switch { "CRITICAL" => 2, "WARNING" => 1, _ => 0 };

    /// <param name="lastPersistedAtUtc">Most recent persisted anomaly with the same (equipment, metric, method), or null.</param>
    public static bool ShouldPersist(DateTime? lastPersistedAtUtc, string? lastSeverity, string severity,
        DateTime detectedAtUtc, TimeSpan window)
    {
        if (lastPersistedAtUtc is null) return true;
        if (lastSeverity is not null && Rank(severity) > Rank(lastSeverity)) return true; // escalation is always recorded
        return detectedAtUtc - lastPersistedAtUtc.Value >= window;
    }
}
