using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Telemetry;

public record IngestResult(bool Success, int? StatusCode, IReadOnlyList<string> Errors, int RowsStored);

public class TelemetryIngestService(WarehouseOpsDbContext db, TimeProvider clock)
{
    public async Task<IngestResult> IngestAsync(TelemetryReading? reading, CancellationToken ct)
    {
        var errors = TelemetryValidator.Validate(reading, clock.GetUtcNow());
        if (errors.Count > 0) return new(false, 400, errors, 0);

        var r = reading!;
        var equipment = await db.Equipment.FirstOrDefaultAsync(e => e.ExternalReference == r.EquipmentId, ct);
        if (equipment is null) return new(false, 404, [$"Unknown equipment '{r.EquipmentId}'."], 0);

        var rows = BuildRows(equipment.Id, r);
        db.TelemetryEvents.AddRange(rows);
        TelemetryValidator.TryParseStatus(r.OperationalStatus, out var status);
        equipment.OperationalStatus = status;
        equipment.TelemetrySource = r.Source!;
        await db.SaveChangesAsync(ct);
        return new(true, null, [], rows.Count);
    }

    /// <summary>Builds rows for one validated reading without saving; the caller saves.</summary>
    public static List<TelemetryEvent> BuildRows(int equipmentId, TelemetryReading r)
    {
        var ts = r.TimestampUtc!.Value.UtcDateTime;
        TelemetryEvent Row(string metric, decimal? v) => new()
        {
            EquipmentId = equipmentId, TimestampUtc = ts, MetricName = metric,
            MetricValue = v!.Value, Unit = Metrics.Units[metric], Source = r.Source!
        };
        return
        [
            Row(Metrics.MotorTemperatureC, r.MotorTemperatureC),
            Row(Metrics.BatteryPercent, r.BatteryPercent),
            Row(Metrics.VibrationIndex, r.VibrationIndex),
            Row(Metrics.TaskDurationSeconds, r.TaskDurationSeconds),
            Row(Metrics.StopRetryCount, r.StopRetryCount)
        ];
    }
}
