using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Data;

namespace WarehouseOps.Web.Controllers;

public record EquipmentDto(int Id, string ExternalReference, string Name, string Type,
    string OperationalStatus, string TelemetrySource, DateTime CreatedAtUtc);

[ApiController]
[Route("api/equipment")]
public class EquipmentController(WarehouseOpsDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EquipmentDto>>> List(CancellationToken ct) =>
        Ok(await Project(db.Equipment.AsNoTracking().OrderBy(e => e.ExternalReference)).ToListAsync(ct));

    /// <summary>Look up by numeric id or by external reference (e.g. AMR-004).</summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<EquipmentDto>> Get(string id, CancellationToken ct)
    {
        var src = db.Equipment.AsNoTracking();
        src = int.TryParse(id, out var n) ? src.Where(e => e.Id == n) : src.Where(e => e.ExternalReference == id);
        var item = await Project(src).FirstOrDefaultAsync(ct);
        return item is null ? NotFound(new ProblemDetails { Title = $"Equipment '{id}' not found.", Status = 404 }) : Ok(item);
    }

    private static IQueryable<EquipmentDto> Project(IQueryable<Domain.Equipment> q) => q.Select(e => new EquipmentDto(
        e.Id, e.ExternalReference, e.Name, e.Type, e.OperationalStatus.ToString(), e.TelemetrySource, e.CreatedAtUtc));
}
