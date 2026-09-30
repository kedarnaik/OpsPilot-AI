using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Incidents;

public class IncidentOptions
{
    public const string Section = "Incident";

    /// <summary>Lowest anomaly severity that opens an incident.</summary>
    public string MinSeverity { get; set; } = "WARNING";

    /// <summary>After an incident is resolved, no new incident is opened for the same equipment for this long.</summary>
    public int CooldownSeconds { get; set; } = 120;
}

public enum IncidentOutcome { Ok, NotFound, InvalidTransition, Invalid, Conflict }

public record IncidentActionResult(IncidentOutcome Outcome, Incident? Incident, string? Error, IReadOnlyList<string> Allowed);

public record IncidentChange(RecordDecision Decision, long? IncidentId);

/// <summary>Creates/deduplicates incidents from anomalies and applies operator lifecycle actions. Never touches equipment.</summary>
public class IncidentService(WarehouseOpsDbContext db, IOptions<IncidentOptions> options, TimeProvider clock, ILogger<IncidentService> log)
{
    private readonly IncidentOptions _opt = options.Value;

    public async Task<IncidentChange> RecordAnomaliesAsync(int equipmentId, string equipmentRef,
        IReadOnlyList<DetectedAnomaly> results, DateTime tsUtc, CancellationToken ct)
    {
        if (results.Count == 0) return new(RecordDecision.NoAction, null);

        var maxSeverity = results.Any(r => r.Severity == "CRITICAL") ? "CRITICAL" : "WARNING";
        var now = clock.GetUtcNow().UtcDateTime;

        var active = await db.Incidents.Where(i => i.EquipmentId == equipmentId &&
            (i.Status == IncidentStatus.Open || i.Status == IncidentStatus.Acknowledged || i.Status == IncidentStatus.Investigating))
            .OrderByDescending(i => i.CreatedAtUtc).FirstOrDefaultAsync(ct);
        var lastResolved = await db.Incidents.Where(i => i.EquipmentId == equipmentId && i.ResolvedAtUtc != null)
            .MaxAsync(i => i.ResolvedAtUtc, ct);

        var decision = IncidentPolicy.Decide(maxSeverity, _opt.MinSeverity, active is not null, lastResolved, now, TimeSpan.FromSeconds(_opt.CooldownSeconds));
        try
        {
            switch (decision)
            {
                case RecordDecision.UpdateExisting:
                    active!.OccurrenceCount++;
                    active.LastOccurrenceAtUtc = tsUtc;
                    active.UpdatedAtUtc = now;
                    if (AnomalyPersistencePolicy.Rank(maxSeverity) > AnomalyPersistencePolicy.Rank(active.Severity))
                    {
                        db.IncidentActivities.Add(Activity(active, ActivityTypes.SeverityEscalated, "system", null, null,
                            $"Severity raised from {active.Severity} to {maxSeverity}.", now));
                        active.Severity = maxSeverity;
                    }
                    await db.SaveChangesAsync(ct);
                    return new(decision, active.Id);

                case RecordDecision.Create:
                    var source = await db.AnomalyEvents.AsNoTracking()
                        .Where(a => a.EquipmentId == equipmentId && a.DetectedAtUtc <= tsUtc && a.DetectedAtUtc > tsUtc.AddMinutes(-5))
                        .OrderByDescending(a => a.DetectedAtUtc).ThenByDescending(a => a.Severity).Select(a => (long?)a.Id).FirstOrDefaultAsync(ct);
                    var incident = new Incident
                    {
                        EquipmentId = equipmentId, AnomalyEventId = source,
                        Title = IncidentPolicy.Title(equipmentRef, maxSeverity, results),
                        Description = IncidentPolicy.Description(results),
                        Severity = maxSeverity, Status = IncidentStatus.Open,
                        CreatedAtUtc = now, UpdatedAtUtc = now, OccurrenceCount = 1, LastOccurrenceAtUtc = tsUtc
                    };
                    db.Incidents.Add(incident);
                    db.IncidentActivities.Add(Activity(incident, ActivityTypes.Created, "system", null, WorkflowName(IncidentStatus.Open),
                        "Opened automatically from detected anomalies.", now));
                    await db.SaveChangesAsync(ct);
                    log.LogInformation("Incident {Id} opened for {Equipment} ({Severity}).", incident.Id, equipmentRef, maxSeverity);
                    return new(decision, incident.Id);

                default:
                    return new(decision, null);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // An operator changed the incident at the same moment; the next detector run will re-evaluate.
            log.LogDebug("Concurrent update of incident for {Equipment}; skipping this occurrence.", equipmentRef);
            return new(RecordDecision.NoAction, active?.Id);
        }
    }

    public async Task<IncidentActionResult> ApplyAsync(long id, IncidentAction action, string? actor, string? comment, CancellationToken ct)
    {
        var incident = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null) return new(IncidentOutcome.NotFound, null, $"Incident {id} not found.", []);

        var (cleanActor, actorError) = CleanActor(actor);
        if (actorError is not null) return Fail(incident, IncidentOutcome.Invalid, actorError);
        var trimmed = comment?.Trim();
        if (trimmed is { Length: > 2000 }) return Fail(incident, IncidentOutcome.Invalid, "comment must be at most 2000 characters.");

        var next = IncidentWorkflow.Next(incident.Status, action);
        if (next is null)
            return Fail(incident, IncidentOutcome.InvalidTransition,
                $"Cannot {IncidentWorkflow.Name(action)} an incident that is {IncidentWorkflow.Name(incident.Status)}.");
        if (action == IncidentAction.Resolve && string.IsNullOrEmpty(trimmed))
            return Fail(incident, IncidentOutcome.Invalid, "Resolution notes are required to resolve an incident.");

        var now = clock.GetUtcNow().UtcDateTime;
        var from = incident.Status;
        incident.Status = next.Value;
        incident.UpdatedAtUtc = now;
        switch (action)
        {
            case IncidentAction.Acknowledge: incident.AcknowledgedBy = cleanActor; incident.AcknowledgedAtUtc = now; break;
            case IncidentAction.Resolve: incident.ResolutionNotes = trimmed; incident.ResolvedAtUtc = now; break;
            case IncidentAction.Close: incident.ClosedAtUtc = now; break;
        }
        db.IncidentActivities.Add(Activity(incident, IncidentWorkflow.ActivityFor(action), cleanActor, WorkflowName(from), WorkflowName(next.Value), trimmed, now));
        return await SaveAsync(incident, ct);
    }

    public async Task<IncidentActionResult> AddCommentAsync(long id, string? actor, string? comment, CancellationToken ct)
    {
        var incident = await db.Incidents.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null) return new(IncidentOutcome.NotFound, null, $"Incident {id} not found.", []);

        var (cleanActor, actorError) = CleanActor(actor);
        if (actorError is not null) return Fail(incident, IncidentOutcome.Invalid, actorError);
        var trimmed = comment?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return Fail(incident, IncidentOutcome.Invalid, "comment is required.");
        if (trimmed.Length > 2000) return Fail(incident, IncidentOutcome.Invalid, "comment must be at most 2000 characters.");
        if (!IncidentWorkflow.CanComment(incident.Status)) return Fail(incident, IncidentOutcome.InvalidTransition, "Closed incidents cannot be commented on.");

        var now = clock.GetUtcNow().UtcDateTime;
        incident.UpdatedAtUtc = now;
        db.IncidentActivities.Add(Activity(incident, ActivityTypes.CommentAdded, cleanActor, null, null, trimmed, now));
        return await SaveAsync(incident, ct);
    }

    private async Task<IncidentActionResult> SaveAsync(Incident incident, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return new(IncidentOutcome.Ok, incident, null, Allowed(incident));
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(IncidentOutcome.Conflict, null, "The incident was changed by someone else. Reload and try again.", []);
        }
    }

    public static IReadOnlyList<string> Allowed(Incident i) => IncidentWorkflow.Allowed(i.Status).Select(IncidentWorkflow.Name).ToList();

    private static IncidentActionResult Fail(Incident i, IncidentOutcome outcome, string error) => new(outcome, i, error, Allowed(i));

    private static string WorkflowName(IncidentStatus s) => IncidentWorkflow.Name(s);

    private static (string Actor, string? Error) CleanActor(string? actor)
    {
        var a = string.IsNullOrWhiteSpace(actor) ? "operator" : actor.Trim();
        return a.Length > 64 ? (a, "actor must be at most 64 characters.") : (a, null);
    }

    private static IncidentActivity Activity(Incident i, string type, string actor, string? from, string? to, string? comment, DateTime ts) => new()
    { Incident = i, ActionType = type, Actor = actor, FromStatus = from, ToStatus = to, Comment = comment, TimestampUtc = ts };
}
