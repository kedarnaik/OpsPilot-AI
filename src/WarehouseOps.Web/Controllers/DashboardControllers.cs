using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Dashboard;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Telemetry;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Web.Controllers;

[ApiController]
public class DashboardController(DashboardService dashboard) : ControllerBase
{
    [HttpGet("api/dashboard/summary")]
    public async Task<ActionResult<SummaryResponse>> Summary(CancellationToken ct) => Ok(await dashboard.GetSummaryAsync(ct));
}

[ApiController]
public class TransportController(ITransportSystemAdapter transport) : ControllerBase
{
    [HttpGet("api/transport/tasks")]
    public async Task<IActionResult> Tasks(CancellationToken ct)
    {
        var status = await transport.GetStatusAsync(ct);
        if (!status.Reachable) return StatusCode(503, new ProblemDetails { Title = "Transport system not connected.", Detail = status.Detail, Status = 503 });
        var orders = await transport.GetTransportOrdersAsync(ct);
        return Ok(new
        {
            mode = status.Mode.ToString().ToUpperInvariant(), label = status.Label,
            tasks = orders.Select(o => new OrderView(o.OrderId, o.Vehicle, o.State, DashboardAggregator.Classify(o.State).ToString(), o.Source))
        });
    }
}

[ApiController]
public class TelemetryController(TelemetryIngestService ingest, AnomalyEvaluationService anomalies, WarehouseOpsDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpPost("api/telemetry")]
    public async Task<IActionResult> Ingest([FromBody] TelemetryReading? reading, CancellationToken ct)
    {
        var result = await ingest.IngestAsync(reading, ct);
        if (result.Success)
        {
            // Telemetry is stored first; detection failure never fails ingestion.
            var eq = await db.Equipment.AsNoTracking().Where(e => e.ExternalReference == reading!.EquipmentId).Select(e => e.Id).FirstAsync(ct);
            var outcome = await anomalies.EvaluateLatestAsync(eq, reading!.EquipmentId!, ct);
            return Accepted(new
            {
                rowsStored = result.RowsStored,
                anomalyDetection = new { available = outcome.DetectorAvailable, anomaliesFound = outcome.Response?.Results.Count, persisted = outcome.Persisted }
            });
        }
        return StatusCode(result.StatusCode ?? 400, new ValidationProblemDetails(new Dictionary<string, string[]> { ["telemetry"] = result.Errors.ToArray() })
        { Status = result.StatusCode ?? 400, Title = "Telemetry rejected." });
    }

    /// <summary>Historical series. metric filter optional; minutes 1..1440 (default 60).</summary>
    [HttpGet("api/equipment/{id}/telemetry")]
    public async Task<IActionResult> History(string id, [FromQuery] int minutes = 60, [FromQuery] string? metric = null, CancellationToken ct = default)
    {
        if (minutes is < 1 or > 1440) return BadRequest(new ProblemDetails { Title = "minutes must be between 1 and 1440.", Status = 400 });
        if (metric is not null && !Metrics.IsKnown(metric)) return BadRequest(new ProblemDetails { Title = $"Unknown metric '{metric}'.", Status = 400 });
        var eq = await FindAsync(id, ct);
        if (eq is null) return NotFound(new ProblemDetails { Title = $"Equipment '{id}' not found.", Status = 404 });

        var from = clock.GetUtcNow().UtcDateTime.AddMinutes(-minutes);
        var q = db.TelemetryEvents.AsNoTracking().Where(t => t.EquipmentId == eq.Id && t.TimestampUtc >= from);
        if (metric is not null) q = q.Where(t => t.MetricName == metric);
        var rows = await q.OrderBy(t => t.TimestampUtc).Select(t => new { t.MetricName, t.TimestampUtc, t.MetricValue, t.Source }).ToListAsync(ct);

        var series = rows.GroupBy(r => r.MetricName).ToDictionary(g => g.Key, g => g.Select(r => new
        { t = DateTime.SpecifyKind(r.TimestampUtc, DateTimeKind.Utc), v = r.MetricValue }).ToList());
        var sources = rows.Select(r => r.Source).Distinct().Select(s => DataSourceClassifier.Classify(s)).ToList();
        return Ok(new { equipmentId = eq.ExternalReference, fromUtc = DateTime.SpecifyKind(from, DateTimeKind.Utc), minutes, sources, units = Metrics.Units, series });
    }

    [HttpGet("api/equipment/{id}/telemetry/latest")]
    public async Task<IActionResult> Latest(string id, CancellationToken ct)
    {
        var eq = await FindAsync(id, ct);
        if (eq is null) return NotFound(new ProblemDetails { Title = $"Equipment '{id}' not found.", Status = 404 });

        var now = clock.GetUtcNow();
        var since = now.UtcDateTime.AddHours(-1);
        var recent = await db.TelemetryEvents.AsNoTracking().Where(t => t.EquipmentId == eq.Id && t.TimestampUtc > since)
            .GroupBy(t => t.MetricName).Select(g => g.OrderByDescending(t => t.TimestampUtc).First()).ToListAsync(ct);

        DateTime? last = recent.Count == 0 ? null : DateTime.SpecifyKind(recent.Max(r => r.TimestampUtc), DateTimeKind.Utc);
        var source = recent.FirstOrDefault()?.Source ?? eq.TelemetrySource;
        return Ok(new
        {
            equipmentId = eq.ExternalReference,
            operationalStatus = eq.OperationalStatus.ToString(),
            lastUpdatedUtc = last,
            ageSeconds = last is null ? (double?)null : Math.Round((now.UtcDateTime - last.Value).TotalSeconds, 1),
            isStale = DashboardAggregator.IsStale(last, now),
            source = DataSourceClassifier.Classify(source),
            message = last is null ? "No telemetry received in the last hour." : null,
            metrics = recent.ToDictionary(r => r.MetricName, r => new
            { value = r.MetricValue, unit = r.Unit, timestampUtc = DateTime.SpecifyKind(r.TimestampUtc, DateTimeKind.Utc) })
        });
    }

    private Task<Domain.Equipment?> FindAsync(string id, CancellationToken ct) =>
        int.TryParse(id, out var n)
            ? db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.Id == n, ct)
            : db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.ExternalReference == id, ct);
}

[ApiController]
public class DemoController(ScenarioState scenarios, WarehouseOpsDbContext db, IWebHostEnvironment env, IConfiguration config) : ControllerBase
{
    private bool Enabled => env.IsDevelopment() || config.GetValue("Demo:EnableScenarioRoutes", false);

    [HttpGet("api/demo/scenarios")]
    public IActionResult List() => Enabled
        ? Ok(new { available = Enum.GetNames<Scenario>(), named = new[] { "healthy", "abnormal-vehicle" }, current = scenarios.Snapshot().ToDictionary(k => k.Key, v => v.Value.ToString()) })
        : NotFound();

    /// <summary>Sets the synthetic scenario. equipmentId omitted = all equipment. Simulation only; controls nothing real.</summary>
    [HttpPost("api/demo/scenarios/{scenarioName}/run")]
    public async Task<IActionResult> Run(string scenarioName, [FromQuery] string? equipmentId, CancellationToken ct)
    {
        if (!Enabled) return NotFound();

        // Named demonstration scenarios from the brief.
        if (string.Equals(scenarioName, "healthy", StringComparison.OrdinalIgnoreCase))
        {
            var all = await db.Equipment.AsNoTracking().Select(e => e.ExternalReference).ToListAsync(ct);
            foreach (var id in all) scenarios.Set(id, Scenario.Normal);
            return Ok(new { scenario = "healthy", applied = all, description = "All vehicles report normal synthetic behaviour." });
        }
        if (string.Equals(scenarioName, "abnormal-vehicle", StringComparison.OrdinalIgnoreCase))
        {
            scenarios.Set("AMR-004", Scenario.Warning);
            return Ok(new { scenario = "abnormal-vehicle", applied = new[] { "AMR-004" }, description = "AMR-004 receives elevated synthetic temperature and repeated stops." });
        }

        if (!ScenarioState.TryParse(scenarioName, out var scenario))
            return BadRequest(new ProblemDetails { Title = $"Unknown scenario '{scenarioName}'. Use: {string.Join(", ", Enum.GetNames<Scenario>())}.", Status = 400 });

        var ids = await db.Equipment.AsNoTracking().Select(e => e.ExternalReference).ToListAsync(ct);
        if (equipmentId is not null)
        {
            if (!ids.Contains(equipmentId)) return NotFound(new ProblemDetails { Title = $"Equipment '{equipmentId}' not found.", Status = 404 });
            ids = [equipmentId];
        }
        foreach (var id in ids) scenarios.Set(id, scenario);
        return Ok(new { scenario = scenario.ToString(), applied = ids });
    }
}
