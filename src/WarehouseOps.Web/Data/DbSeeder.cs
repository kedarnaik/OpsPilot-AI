using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Data;

/// <summary>Idempotent, additive seed. Never deletes or overwrites existing rows.</summary>
public static class DbSeeder
{
    public static readonly string[] DemoEquipmentIds = ["AMR-001", "AMR-002", "AMR-003", "AMR-004", "AMR-005"];

    /// <summary>
    /// Loads curated demonstration SOP markdown files (database/seed/sop, copied next to the binaries) into knowledge_document.
    /// Inserts missing documents and refreshes changed content; never deletes.
    /// </summary>
    public static async Task SeedKnowledgeAsync(WarehouseOpsDbContext db, TimeProvider clock, string directory, CancellationToken ct = default)
    {
        if (!Directory.Exists(directory)) return;
        var existing = await db.KnowledgeDocuments.ToDictionaryAsync(d => d.Source, ct);
        foreach (var file in Directory.GetFiles(directory, "*.md").OrderBy(f => f, StringComparer.Ordinal))
        {
            var source = Path.GetFileNameWithoutExtension(file);
            var content = (await File.ReadAllTextAsync(file, ct)).Replace("\r\n", "\n").Trim();
            var firstLine = content.Split('\n')[0].TrimStart('#', ' ').Trim();
            var title = firstLine.Length > 0 ? firstLine : source;
            if (existing.TryGetValue(source, out var doc))
            {
                if (doc.Content == content && doc.Title == title) continue;
                doc.Content = content; doc.Title = title; doc.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
            }
            else db.KnowledgeDocuments.Add(new KnowledgeDocument { Source = source, Title = title, Content = content, UpdatedAtUtc = clock.GetUtcNow().UtcDateTime });
        }
        await db.SaveChangesAsync(ct);
    }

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
