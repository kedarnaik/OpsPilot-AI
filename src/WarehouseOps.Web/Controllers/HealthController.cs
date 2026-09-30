using Microsoft.AspNetCore.Mvc;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Web.Controllers;

public record TransportHealth(string Mode, string Label, bool Reachable, string? Detail, string? SourceVersion);
public record HealthResponse(string Status, bool DatabaseReachable, TransportHealth Transport, DateTime TimestampUtc);

[ApiController]
[Route("api/health")]
public class HealthController(WarehouseOpsDbContext db, ITransportSystemAdapter transport, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken ct)
    {
        var dbOk = await CanConnectAsync(ct);
        var s = await transport.GetStatusAsync(ct);
        var t = new TransportHealth(s.Mode.ToString().ToUpperInvariant(), s.Label, s.Reachable, s.Detail, s.SourceVersion);
        // Demo adapter is always "reachable"; an unreachable openTCS degrades but does not fail the app.
        var status = !dbOk ? "Unhealthy" : s.Reachable ? "Healthy" : "Degraded";
        var body = new HealthResponse(status, dbOk, t, clock.GetUtcNow().UtcDateTime);
        return dbOk ? Ok(body) : StatusCode(StatusCodes.Status503ServiceUnavailable, body);
    }

    private async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        try { return await db.Database.CanConnectAsync(ct); }
        catch (Exception) { return false; }
    }
}
