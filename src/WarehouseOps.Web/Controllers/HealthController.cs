using Microsoft.AspNetCore.Mvc;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Copilot;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Web.Controllers;

public record TransportHealth(string Mode, string Label, bool Reachable, string? Detail, string? SourceVersion);
public record DetectorHealth(bool Reachable, string? Version);
public record CopilotHealth(bool Available, string? Model, string? Detail);
public record HealthResponse(string Status, bool DatabaseReachable, TransportHealth Transport, DetectorHealth AnomalyDetector, CopilotHealth Copilot, DateTime TimestampUtc);

[ApiController]
[Route("api/health")]
public class HealthController(WarehouseOpsDbContext db, ITransportSystemAdapter transport, AnomalyClient detector, CopilotClient copilot, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken ct)
    {
        var dbOk = await CanConnectAsync(ct);
        var s = await transport.GetStatusAsync(ct);
        var t = new TransportHealth(s.Mode.ToString().ToUpperInvariant(), s.Label, s.Reachable, s.Detail, s.SourceVersion);
        // Demo adapter is always "reachable"; an unreachable openTCS degrades but does not fail the app.
        var version = await detector.PingAsync(ct);
        var status = !dbOk ? "Unhealthy" : (s.Reachable && version is not null) ? "Healthy" : "Degraded";
        var body = new HealthResponse(status, dbOk, t, new DetectorHealth(version is not null, version), await CopilotAsync(ct), clock.GetUtcNow().UtcDateTime);
        return dbOk ? Ok(body) : StatusCode(StatusCodes.Status503ServiceUnavailable, body);
    }

    // The AI copilot is optional: its state is reported here but never degrades the overall status.
    private async Task<CopilotHealth> CopilotAsync(CancellationToken ct)
    {
        var s = await copilot.StatusAsync(ct);
        if (!s.ServiceReachable) return new(false, null, "AI service unavailable (Python service not reachable).");
        if (!s.OllamaReachable) return new(false, s.Model, "AI service unavailable (Ollama not reachable).");
        return s.ModelAvailable ? new(true, s.Model, null) : new(false, s.Model, $"Model '{s.Model}' is not installed in Ollama.");
    }

    private async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        try { return await db.Database.CanConnectAsync(ct); }
        catch (Exception) { return false; }
    }
}
