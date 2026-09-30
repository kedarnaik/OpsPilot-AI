using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Data;

/// <summary>Idempotent, additive seed. Never deletes or overwrites existing rows.</summary>
public static class DbSeeder
{
    public static readonly string[] DemoEquipmentIds = ["AMR-001", "AMR-002", "AMR-003", "AMR-004", "AMR-005"];

    public static async Task SeedAsync(WarehouseOpsDbContext db, TimeProvider clock, CancellationToken ct = default)
    {
        var existing = await db.Equipment.Select(e => e.ExternalReference).ToListAsync(ct);
        foreach (var id in DemoEquipmentIds.Except(existing))
        {
            db.Equipment.Add(new Equipment
            {
                ExternalReference = id,
                Name = $"Autonomous Mobile Robot {id[^3..]}",
                Type = "AMR",
                OperationalStatus = OperationalStatus.Normal,
                TelemetrySource = "synthetic-telemetry",
                CreatedAtUtc = clock.GetUtcNow().UtcDateTime
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
