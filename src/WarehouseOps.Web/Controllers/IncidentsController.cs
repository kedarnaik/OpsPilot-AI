using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;
using WarehouseOps.Web.Incidents;

namespace WarehouseOps.Web.Controllers;

public record IncidentDto(long Id, string EquipmentId, string Title, string Severity, string Status, DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc, string? AcknowledgedBy, int OccurrenceCount, IReadOnlyList<string> AllowedActions);

/// <param name="Actor">Free-text operator name (single-operator demo, no authentication). Defaults to "operator".</param>
/// <param name="Comment">Comment, or resolution notes for /resolve.</param>
public record IncidentActionRequest(string? Actor, string? Comment);

[ApiController]
[Route("api/incidents")]
public class IncidentsController(WarehouseOpsDbContext db, IncidentService incidents) : ControllerBase
{
    private static readonly string[] StatusNames = Enum.GetNames<IncidentStatus>();

    /// <summary>List incidents. status = OPEN|ACKNOWLEDGED|INVESTIGATING|RESOLVED|CLOSED|ACTIVE|ALL (default ALL).</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? equipmentId, [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        if (limit is < 1 or > 200) return BadRequest(new ProblemDetails { Title = "limit must be between 1 and 200.", Status = 400 });
        var q = db.Incidents.AsNoTracking().AsQueryable();

        var s = status?.Trim();
        if (!string.IsNullOrEmpty(s) && !s.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            if (s.Equals("ACTIVE", StringComparison.OrdinalIgnoreCase))
                q = q.Where(i => i.Status == IncidentStatus.Open || i.Status == IncidentStatus.Acknowledged || i.Status == IncidentStatus.Investigating);
            else if (Enum.TryParse<IncidentStatus>(s, true, out var parsed) && StatusNames.Contains(parsed.ToString()))
                q = q.Where(i => i.Status == parsed);
            else
                return BadRequest(new ProblemDetails { Title = $"Unknown status '{status}'.", Status = 400 });
        }
        if (!string.IsNullOrWhiteSpace(equipmentId)) q = q.Where(i => i.Equipment!.ExternalReference == equipmentId);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(i => i.CreatedAtUtc).ThenByDescending(i => i.Id).Take(limit)
            .Select(i => new { i, Ref = i.Equipment!.ExternalReference }).ToListAsync(ct);
        return Ok(new { total, returned = rows.Count, items = rows.Select(r => ToDto(r.i, r.Ref)) });
    }

    /// <summary>Most recent operator/system incident activity across all incidents (for the overview feed).</summary>
    [HttpGet("activity")]
    public async Task<IActionResult> Activity([FromQuery] int limit = 10, CancellationToken ct = default)
    {
        if (limit is < 1 or > 100) return BadRequest(new ProblemDetails { Title = "limit must be between 1 and 100.", Status = 400 });
        var items = await db.IncidentActivities.AsNoTracking().OrderByDescending(a => a.TimestampUtc).ThenByDescending(a => a.Id).Take(limit)
            .Select(a => new
            {
                a.Id, a.IncidentId, equipmentId = a.Incident!.Equipment!.ExternalReference, incidentTitle = a.Incident.Title,
                a.ActionType, a.Actor, a.FromStatus, a.ToStatus, a.Comment, timestampUtc = a.TimestampUtc
            }).ToListAsync(ct);
        return Ok(new { items });
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var row = await db.Incidents.AsNoTracking().Where(i => i.Id == id)
            .Select(i => new { i, Ref = i.Equipment!.ExternalReference }).FirstOrDefaultAsync(ct);
        if (row is null) return NotFound(new ProblemDetails { Title = $"Incident {id} not found.", Status = 404 });
        return Ok(await DetailAsync(row.i, row.Ref, ct));
    }

    [HttpPost("{id:long}/acknowledge")]
    public Task<IActionResult> Acknowledge(long id, [FromBody] IncidentActionRequest? body, CancellationToken ct) => Act(id, IncidentAction.Acknowledge, body, ct);

    [HttpPost("{id:long}/investigate")]
    public Task<IActionResult> Investigate(long id, [FromBody] IncidentActionRequest? body, CancellationToken ct) => Act(id, IncidentAction.Investigate, body, ct);

    [HttpPost("{id:long}/resolve")]
    public Task<IActionResult> Resolve(long id, [FromBody] IncidentActionRequest? body, CancellationToken ct) => Act(id, IncidentAction.Resolve, body, ct);

    [HttpPost("{id:long}/close")]
    public Task<IActionResult> Close(long id, [FromBody] IncidentActionRequest? body, CancellationToken ct) => Act(id, IncidentAction.Close, body, ct);

    [HttpPost("{id:long}/comments")]
    public async Task<IActionResult> Comment(long id, [FromBody] IncidentActionRequest? body, CancellationToken ct) =>
        await Respond(await incidents.AddCommentAsync(id, body?.Actor, body?.Comment, ct), ct);

    private async Task<IActionResult> Act(long id, IncidentAction action, IncidentActionRequest? body, CancellationToken ct) =>
        await Respond(await incidents.ApplyAsync(id, action, body?.Actor, body?.Comment, ct), ct);

    private async Task<IActionResult> Respond(IncidentActionResult r, CancellationToken ct)
    {
        switch (r.Outcome)
        {
            case IncidentOutcome.Ok:
                var eqRef = await db.Equipment.AsNoTracking().Where(e => e.Id == r.Incident!.EquipmentId).Select(e => e.ExternalReference).FirstAsync(ct);
                return Ok(await DetailAsync(r.Incident!, eqRef, ct));
            case IncidentOutcome.NotFound:
                return NotFound(new ProblemDetails { Title = r.Error, Status = 404 });
            case IncidentOutcome.Invalid:
                return BadRequest(new ProblemDetails { Title = r.Error, Status = 400 });
            default: // InvalidTransition, Conflict
                return Conflict(new ProblemDetails
                {
                    Title = r.Error, Status = 409,
                    Extensions = { ["allowedActions"] = r.Allowed }
                });
        }
    }

    private async Task<object> DetailAsync(Incident i, string equipmentRef, CancellationToken ct)
    {
        var activities = await db.IncidentActivities.AsNoTracking().Where(a => a.IncidentId == i.Id)
            .OrderBy(a => a.TimestampUtc).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.ActionType, a.Actor, a.FromStatus, a.ToStatus, a.Comment, timestampUtc = a.TimestampUtc }).ToListAsync(ct);

        // Evidence: anomalies for this equipment from just before the incident opened until it was closed (or now), capped.
        var from = i.CreatedAtUtc.AddMinutes(-1);
        var until = i.ClosedAtUtc ?? DateTime.UtcNow.AddMinutes(1);
        var evidence = await db.AnomalyEvents.AsNoTracking()
            .Where(a => a.EquipmentId == i.EquipmentId && a.DetectedAtUtc >= from && a.DetectedAtUtc <= until)
            .OrderByDescending(a => a.DetectedAtUtc).ThenBy(a => a.Id).Take(30)
            .Select(a => new
            {
                a.Id, a.DetectionMethod, a.MetricName, a.ObservedValue, threshold = a.BaselineValue, a.Severity, a.Explanation,
                detectedAtUtc = a.DetectedAtUtc, a.TelemetryEventId
            }).ToListAsync(ct);

        return new
        {
            incident = ToDto(i, equipmentRef),
            i.Description, i.ResolutionNotes, sourceAnomalyId = i.AnomalyEventId, i.LastOccurrenceAtUtc,
            i.AcknowledgedAtUtc, i.ResolvedAtUtc, i.ClosedAtUtc,
            canComment = IncidentWorkflow.CanComment(i.Status),
            activities, evidence
        };
    }

    private static IncidentDto ToDto(Incident i, string equipmentRef) => new(i.Id, equipmentRef, i.Title, i.Severity,
        IncidentWorkflow.Name(i.Status), i.CreatedAtUtc, i.UpdatedAtUtc, i.AcknowledgedBy, i.OccurrenceCount, IncidentService.Allowed(i));
}
