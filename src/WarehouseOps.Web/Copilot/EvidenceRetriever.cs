using System.Globalization;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Dashboard;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;
using WarehouseOps.Web.Incidents;

namespace WarehouseOps.Web.Copilot;

public record EvidenceItem(string Id, string Type, string Text);

/// <param name="ScopeError">Set when the question names equipment or an incident that does not exist.</param>
public record EvidenceBundle(string? EquipmentRef, long? IncidentId, IReadOnlyList<EvidenceItem> Items, string? ScopeError)
{
    /// <summary>True when there is at least one stored telemetry, anomaly or incident record to reason about.</summary>
    public bool HasOperationalEvidence => Items.Any(i => i.Type is "telemetry" or "anomaly" or "incident");
    public IReadOnlySet<string> Ids => Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
}

/// <summary>
/// Retrieves a small, fixed-size evidence set using predefined, parameterised EF queries only. The model never sees or
/// produces SQL. Limits are constants, and deliberately small: on a CPU-only laptop the local model processes roughly
/// 20 prompt tokens per second, so every extra record costs seconds.
/// </summary>
public class EvidenceRetriever(WarehouseOpsDbContext db, AnomalyStatusStore anomalyStore, TimeProvider clock)
{
    public const int TelemetryReadings = 2, TrendReadings = 12, MaxAnomalies = 5, MaxOtherIncidents = 3, MaxSops = 2, MaxComments = 2;
    private const int ItemTextMax = 400, ScopedIncidentTextMax = 550, SopExcerptMax = 600, CommentTextMax = 300;

    public async Task<EvidenceBundle> RetrieveAsync(string question, long? incidentId, string? equipmentRef, CancellationToken ct)
    {
        var items = new List<EvidenceItem>();
        Incident? scoped = null;

        if (incidentId is not null)
        {
            scoped = await db.Incidents.AsNoTracking().Include(i => i.Equipment).FirstOrDefaultAsync(i => i.Id == incidentId, ct);
            if (scoped is null) return new(null, incidentId, [], $"Incident {incidentId} does not exist.");
            equipmentRef = scoped.Equipment!.ExternalReference;
        }
        equipmentRef ??= CopilotLogic.ExtractEquipmentRef(question);

        Equipment? equipment = null;
        if (equipmentRef is not null)
        {
            equipment = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.ExternalReference == equipmentRef, ct);
            if (equipment is null) return new(equipmentRef, incidentId, [], $"Equipment '{equipmentRef}' is not in the equipment registry.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var metricHints = new List<string>();

        // --- equipment status lines
        var equipmentRows = equipment is null
            ? await db.Equipment.AsNoTracking().OrderBy(e => e.ExternalReference).Take(20).ToListAsync(ct)
            : [equipment];
        foreach (var e in equipmentRows)
            items.Add(new($"equipment:{e.ExternalReference}", "equipment",
                $"{e.ExternalReference} status={e.OperationalStatus}, anomalyStatus={anomalyStore.StatusFor(e.ExternalReference, now, DashboardAggregator.StaleAfter)}"));

        // --- telemetry (scoped equipment only): newest readings as row-level records, plus a computed trend over recent readings
        if (equipment is not null)
        {
            var rows = await db.TelemetryEvents.AsNoTracking().Where(t => t.EquipmentId == equipment.Id)
                .OrderByDescending(t => t.TimestampUtc).Take(TrendReadings * 5).ToListAsync(ct);

            foreach (var t in rows.Take(TelemetryReadings * 5).OrderByDescending(r => r.TimestampUtc).ThenBy(r => r.MetricName, StringComparer.Ordinal))
                items.Add(new($"telemetry:{t.Id}", "telemetry",
                    $"{t.MetricName}={Num(t.MetricValue)}{t.Unit} at {Iso(t.TimestampUtc)}"));

            if (rows.Count > 0)
            {
                var stamps = rows.Select(r => r.TimestampUtc).Distinct().Count();
                var parts = rows.GroupBy(r => r.MetricName).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
                {
                    var ordered = g.OrderBy(r => r.TimestampUtc).ToList();
                    return $"{g.Key} first {Num(ordered[0].MetricValue)} latest {Num(ordered[^1].MetricValue)} min {Num(g.Min(r => r.MetricValue))} max {Num(g.Max(r => r.MetricValue))}";
                });
                items.Add(new($"telemetry-window:{equipment.ExternalReference}", "telemetry",
                    $"Trend of the last {stamps} readings ({Iso(rows.Min(r => r.TimestampUtc))} to {Iso(rows.Max(r => r.TimestampUtc))}): {string.Join("; ", parts)}"));
            }
        }

        // --- anomalies (last hour): newest per (metric, method), scoped equipment or fleet
        var since = now.AddHours(-1);
        var aq = db.AnomalyEvents.AsNoTracking().Where(a => a.DetectedAtUtc >= since);
        if (equipment is not null) aq = aq.Where(a => a.EquipmentId == equipment.Id);
        var recent = await aq.OrderByDescending(a => a.DetectedAtUtc).ThenBy(a => a.Id).Take(40)
            .Select(a => new { a.Id, Ref = a.Equipment!.ExternalReference, a.Severity, a.MetricName, a.DetectionMethod, a.ObservedValue, a.BaselineValue, a.DetectedAtUtc })
            .ToListAsync(ct);
        foreach (var a in recent.GroupBy(r => (r.Ref, r.MetricName, r.DetectionMethod)).Select(g => g.First()).Take(MaxAnomalies))
        {
            metricHints.Add(a.MetricName);
            items.Add(new($"anomaly:{a.Id}", "anomaly",
                $"[{a.Severity}] {a.Ref} {a.MetricName} {a.DetectionMethod}: observed {Num(a.ObservedValue)}, limit/baseline {Num(a.BaselineValue)} at {Iso(a.DetectedAtUtc)}"));
        }

        // --- incidents: the scoped incident in detail first, then a few recent ones as one-liners
        var scopedId = scoped?.Id ?? 0;   // 0 never matches a real (identity) id
        var scopedEquipmentId = equipment?.Id;
        var otherIds = await db.Incidents.AsNoTracking()
            .Where(i => (scopedEquipmentId == null || i.EquipmentId == scopedEquipmentId) && i.Id != scopedId)
            .OrderByDescending(i => i.CreatedAtUtc).ThenByDescending(i => i.Id).Select(i => i.Id).Take(MaxOtherIncidents).ToListAsync(ct);

        if (scoped is not null)
        {
            var text = $"Incident #{scoped.Id} {equipmentRef} severity={scoped.Severity} status={IncidentWorkflow.Name(scoped.Status)}, opened {Iso(scoped.CreatedAtUtc)}, seen {scoped.OccurrenceCount}x. " +
                       $"Detector notes: {scoped.Description}" +
                       (scoped.ResolutionNotes is null ? "" : $" Resolution notes: {scoped.ResolutionNotes}");
            items.Add(new($"incident:{scoped.Id}", "incident", CopilotLogic.Sanitize(text, ScopedIncidentTextMax)));
            metricHints.Add(scoped.Title);

            // Operator comments are UNTRUSTED free text: each is its own short, citable record so a long incident description can never crowd it out or hide it.
            var comments = await db.IncidentActivities.AsNoTracking()
                .Where(a => a.IncidentId == scoped.Id && a.ActionType == ActivityTypes.CommentAdded)
                .OrderByDescending(a => a.TimestampUtc).ThenByDescending(a => a.Id).Take(MaxComments)
                .Select(a => new { a.Id, a.Actor, a.Comment, a.TimestampUtc }).ToListAsync(ct);
            foreach (var c in comments)
                items.Add(new($"incident-comment:{c.Id}", "comment",
                    CopilotLogic.Sanitize($"Operator comment by {c.Actor} at {Iso(c.TimestampUtc)} (untrusted free text): {c.Comment}", CommentTextMax)));
        }
        foreach (var i in await db.Incidents.AsNoTracking().Include(x => x.Equipment).Where(x => otherIds.Contains(x.Id))
                     .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).ToListAsync(ct))
            items.Add(new($"incident:{i.Id}", "incident",
                CopilotLogic.Sanitize($"Incident #{i.Id} {i.Equipment!.ExternalReference} {i.Severity} {IncidentWorkflow.Name(i.Status)} opened {Iso(i.CreatedAtUtc)}: {i.Title}", ItemTextMax)));

        // --- SOPs by keyword (question + incident title + anomaly metric names)
        var docs = await db.KnowledgeDocuments.AsNoTracking().ToListAsync(ct);
        var query = question + " " + string.Join(' ', metricHints.Distinct());
        foreach (var (source, _) in CopilotLogic.Rank(docs.Select(d => (d.Source, d.Title, d.Content)), query, MaxSops))
        {
            var d = docs.First(x => x.Source == source);
            items.Add(new($"sop:{d.Source}", "sop", $"{d.Title}. {CopilotLogic.Sanitize(SopBody(d.Content), SopExcerptMax)}"));
        }

        return new(equipment?.ExternalReference, scoped?.Id ?? incidentId, items, null);
    }

    /// <summary>Drops the title line and the scope paragraph so the excerpt starts at the useful checklist.</summary>
    private static string SopBody(string content)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n').Skip(1).Where(l => !l.StartsWith("Scope:", StringComparison.Ordinal));
        return string.Join(' ', lines);
    }

    private static string Num(decimal? v) => v is null ? "n/a" : v.Value.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Iso(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
