using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Copilot;
using WarehouseOps.Web.Data;

namespace WarehouseOps.Web.Controllers;

public record AskRequest(string? Question, long? IncidentId, string? EquipmentId);

[ApiController]
[Route("api/copilot")]
public class CopilotController(CopilotService copilot, CopilotClient client, WarehouseOpsDbContext db) : ControllerBase
{
    /// <summary>Ask a question about an incident, one piece of equipment, or the fleet. Read-only; answers cite retrieved records.</summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] AskRequest? body, CancellationToken ct)
    {
        var r = await copilot.AskAsync(body?.Question, body?.IncidentId, body?.EquipmentId, ct);
        return r.Outcome switch
        {
            CopilotOutcome.Ok => Ok(r.Answer),
            CopilotOutcome.Invalid => BadRequest(new ProblemDetails { Title = r.Error, Status = 400 }),
            CopilotOutcome.NotFound => NotFound(new ProblemDetails { Title = r.Error, Status = 404 }),
            CopilotOutcome.TimedOut => StatusCode(504, new ProblemDetails { Title = "AI answer timed out", Detail = r.Error, Status = 504 }),
            CopilotOutcome.Busy => StatusCode(429, new ProblemDetails { Title = "AI is busy", Detail = r.Error, Status = 429 }),
            CopilotOutcome.BadOutput => StatusCode(502, new ProblemDetails { Title = "AI answer could not be used", Detail = r.Error, Status = 502 }),
            _ => StatusCode(503, new ProblemDetails { Title = "AI service unavailable", Detail = r.Error, Status = 503 })
        };
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct) => Ok(await client.StatusAsync(ct));

    /// <summary>Recent question history (optionally for one incident).</summary>
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions([FromQuery] long? incidentId, [FromQuery] int limit = 10, CancellationToken ct = default)
    {
        if (limit is < 1 or > 50) return BadRequest(new ProblemDetails { Title = "limit must be between 1 and 50.", Status = 400 });
        var q = db.CopilotSessions.AsNoTracking().AsQueryable();
        if (incidentId is not null) q = q.Where(s => s.IncidentId == incidentId);
        var items = await q.OrderByDescending(s => s.CreatedAtUtc).ThenByDescending(s => s.Id).Take(limit)
            .Select(s => new { s.Id, s.IncidentId, s.Question, s.Model, s.ElapsedMs, createdAtUtc = s.CreatedAtUtc }).ToListAsync(ct);
        return Ok(new { items });
    }
}
