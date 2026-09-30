using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Incidents;

public enum IncidentAction { Acknowledge, Investigate, Resolve, Close }

public static class ActivityTypes
{
    public const string Created = "CREATED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string InvestigationStarted = "INVESTIGATION_STARTED";
    public const string CommentAdded = "COMMENT_ADDED";
    public const string Resolved = "RESOLVED";
    public const string Closed = "CLOSED";
    public const string SeverityEscalated = "SEVERITY_ESCALATED";
}

/// <summary>Pure lifecycle rules: OPEN -> ACKNOWLEDGED -> INVESTIGATING -> RESOLVED -> CLOSED, no skipping, no going back.</summary>
public static class IncidentWorkflow
{
    public static IncidentStatus? Next(IncidentStatus from, IncidentAction action) => (from, action) switch
    {
        (IncidentStatus.Open, IncidentAction.Acknowledge) => IncidentStatus.Acknowledged,
        (IncidentStatus.Acknowledged, IncidentAction.Investigate) => IncidentStatus.Investigating,
        (IncidentStatus.Investigating, IncidentAction.Resolve) => IncidentStatus.Resolved,
        (IncidentStatus.Resolved, IncidentAction.Close) => IncidentStatus.Closed,
        _ => null
    };

    public static IReadOnlyList<IncidentAction> Allowed(IncidentStatus from) =>
        Enum.GetValues<IncidentAction>().Where(a => Next(from, a) is not null).ToList();

    public static bool IsActive(IncidentStatus s) => s is IncidentStatus.Open or IncidentStatus.Acknowledged or IncidentStatus.Investigating;

    /// <summary>Comments are allowed until the incident is closed.</summary>
    public static bool CanComment(IncidentStatus s) => s != IncidentStatus.Closed;

    public static string ActivityFor(IncidentAction a) => a switch
    {
        IncidentAction.Acknowledge => ActivityTypes.Acknowledged,
        IncidentAction.Investigate => ActivityTypes.InvestigationStarted,
        IncidentAction.Resolve => ActivityTypes.Resolved,
        _ => ActivityTypes.Closed
    };

    public static string Name(IncidentStatus s) => s.ToString().ToUpperInvariant();
    public static string Name(IncidentAction a) => a.ToString().ToLowerInvariant();
}

public enum RecordDecision { NoAction, Create, UpdateExisting, SuppressedByCooldown }

/// <summary>Pure incident creation / deduplication rule.</summary>
public static class IncidentPolicy
{
    public static RecordDecision Decide(string maxSeverity, string minSeverity, bool hasActiveIncident,
        DateTime? lastResolvedAtUtc, DateTime nowUtc, TimeSpan cooldown)
    {
        if (AnomalyPersistencePolicy.Rank(maxSeverity) < AnomalyPersistencePolicy.Rank(minSeverity)) return RecordDecision.NoAction;
        if (hasActiveIncident) return RecordDecision.UpdateExisting;
        if (lastResolvedAtUtc is not null && nowUtc - lastResolvedAtUtc.Value < cooldown) return RecordDecision.SuppressedByCooldown;
        return RecordDecision.Create;
    }

    public static string Title(string equipmentRef, string severity, IEnumerable<DetectedAnomaly> results)
    {
        var metrics = results.Select(r => Friendly(r.Metric)).Distinct().Take(3).ToList();
        return $"{equipmentRef} {severity}: {string.Join(", ", metrics)}";
    }

    public static string Description(IEnumerable<DetectedAnomaly> results)
    {
        var text = string.Join(" ", results.Take(6).Select(r => $"[{r.Severity}] {r.Explanation}"));
        return text.Length > 1000 ? text[..1000] : text;
    }

    private static string Friendly(string metric) => metric switch
    {
        "motorTemperatureC" => "motor temperature",
        "batteryPercent" => "battery",
        "vibrationIndex" => "vibration",
        "taskDurationSeconds" => "task duration",
        "stopRetryCount" => "stops/retries",
        _ => metric
    };
}
