using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Telemetry;

namespace WarehouseOps.Web.Controllers;

public record AnomalyDto(long Id, string EquipmentId, long? TelemetryEventId, string Method, string Metric,
    decimal ObservedValue, decimal? BaselineOrThreshold, string Severity, string Explanation, DateTime DetectedAtUtc);

[ApiController]
[Route("api/anomalies")]
public class AnomalyController(WarehouseOpsDbContext db, AnomalyEvaluationService evaluator, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? equipmentId, [FromQuery] int minutes = 60, [FromQuery] int limit = 50, CancellationToken ct = default)
    {
        if (minutes is < 1 or > 1440) return BadRequest(new ProblemDetails { Title = "minutes must be between 1 and 1440.", Status = 400 });
        if (limit is < 1 or > 200) return BadRequest(new ProblemDetails { Title = "limit must be between 1 and 200.", Status = 400 });

        var since = clock.GetUtcNow().UtcDateTime.AddMinutes(-minutes);
        var q = db.AnomalyEvents.AsNoTracking().Where(a => a.DetectedAtUtc >= since);
        if (!string.IsNullOrWhiteSpace(equipmentId)) q = q.Where(a => a.Equipment!.ExternalReference == equipmentId);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.DetectedAtUtc).ThenBy(a => a.Id).Take(limit).Select(Map).ToListAsync(ct);
        return Ok(new { total, returned = items.Count, items });
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var item = await db.AnomalyEvents.AsNoTracking().Where(a => a.Id == id).Select(Map).FirstOrDefaultAsync(ct);
        if (item is null) return NotFound(new ProblemDetails { Title = $"Anomaly {id} not found.", Status = 404 });
        var evidence = item.TelemetryEventId is null ? null : await db.TelemetryEvents.AsNoTracking()
            .Where(t => t.Id == item.TelemetryEventId).Select(t => new { t.Id, t.MetricName, t.MetricValue, t.Unit, t.Source, t.TimestampUtc })
            .FirstOrDefaultAsync(ct);
        return Ok(new { anomaly = item, supportingTelemetry = evidence });
    }

    /// <summary>Evaluates a supplied reading against stored history using the Python detector. Does not persist anything.</summary>
    [HttpPost("evaluate")]
    public async Task<IActionResult> Evaluate([FromBody] TelemetryReading? reading, CancellationToken ct)
    {
        var errors = TelemetryValidator.Validate(reading, clock.GetUtcNow());
        if (errors.Count > 0)
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]> { ["telemetry"] = errors.ToArray() }) { Title = "Reading rejected." });

        var eq = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.ExternalReference == reading!.EquipmentId, ct);
        if (eq is null) return NotFound(new ProblemDetails { Title = $"Unknown equipment '{reading!.EquipmentId}'.", Status = 404 });

        var outcome = await evaluator.EvaluateReadingAsync(eq.Id, reading!, ct);
        if (!outcome.DetectorAvailable)
            return StatusCode(503, new ProblemDetails { Title = "Anomaly detection service unavailable.", Detail = outcome.Error, Status = 503 });
        return Ok(outcome.Response);
    }

    private static readonly System.Linq.Expressions.Expression<Func<Domain.AnomalyEvent, AnomalyDto>> Map = a => new AnomalyDto(
        a.Id, a.Equipment!.ExternalReference, a.TelemetryEventId, a.DetectionMethod, a.MetricName, a.ObservedValue,
        a.BaselineValue, a.Severity, a.Explanation, a.DetectedAtUtc);
}
