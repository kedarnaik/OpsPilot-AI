using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;
using WarehouseOps.Web.Incidents;
using WarehouseOps.Web.Telemetry;

namespace WarehouseOps.Web.Anomalies;

/// <param name="DetectorAvailable">False when the Python service could not be reached or answered badly.</param>
public record EvaluationOutcome(bool DetectorAvailable, EvalResponse? Response, int Persisted, string? Error);

public class AnomalyEvaluationService(WarehouseOpsDbContext db, AnomalyClient client, AnomalyStatusStore store,
    IncidentService incidents, IOptions<AnomalyOptions> options, TimeProvider clock, ILogger<AnomalyEvaluationService> log)
{
    private readonly AnomalyOptions _opt = options.Value;

    /// <summary>Evaluates the newest stored reading of an asset against its recent history and persists the results.</summary>
    public async Task<EvaluationOutcome> EvaluateLatestAsync(int equipmentId, string externalRef, CancellationToken ct)
    {
        if (!_opt.Enabled) return new(false, null, 0, "Anomaly detection disabled by configuration.");

        var take = (_opt.HistoryReadings + 1) * Metrics.Units.Count;
        var rows = await db.TelemetryEvents.AsNoTracking().Where(t => t.EquipmentId == equipmentId)
            .OrderByDescending(t => t.TimestampUtc).Take(take).ToListAsync(ct);
        var groups = rows.GroupBy(r => r.TimestampUtc).OrderByDescending(g => g.Key).ToList();
        if (groups.Count == 0) return new(true, null, 0, "No telemetry to evaluate.");

        var current = groups[0];
        var oldest = current.Key - TimeSpan.FromSeconds(_opt.HistoryMaxAgeSeconds);
        var request = new EvalRequest(externalRef, Utc(current.Key), ToReading(current),
            groups.Skip(1).Where(g => g.Key >= oldest).Reverse().Select(g => ToHistory(g)).ToList());

        var now = clock.GetUtcNow().UtcDateTime;
        var response = await CallAsync(request, ct);
        if (response is null) return new(false, null, 0, store.LastError);

        store.Record(externalRef, response.Results.Select(r => new ActiveAnomaly(r.Metric, r.Method, r.Severity)).ToList(), now);
        var persisted = await PersistAsync(equipmentId, response, current.ToDictionary(r => r.MetricName, r => r.Id), Utc(current.Key), ct);
        await incidents.RecordAnomaliesAsync(equipmentId, externalRef, response.Results, Utc(current.Key), ct);
        return new(true, response, persisted, null);
    }

    /// <summary>Evaluates a supplied (not necessarily stored) reading against stored history. Persists nothing.</summary>
    public async Task<EvaluationOutcome> EvaluateReadingAsync(int equipmentId, TelemetryReading reading, CancellationToken ct)
    {
        var take = _opt.HistoryReadings * Metrics.Units.Count;
        var ts = reading.TimestampUtc!.Value.UtcDateTime;
        var oldest = ts - TimeSpan.FromSeconds(_opt.HistoryMaxAgeSeconds);
        var rows = await db.TelemetryEvents.AsNoTracking().Where(t => t.EquipmentId == equipmentId && t.TimestampUtc < ts && t.TimestampUtc >= oldest)
            .OrderByDescending(t => t.TimestampUtc).Take(take).ToListAsync(ct);
        var history = rows.GroupBy(r => r.TimestampUtc).OrderBy(g => g.Key).Select(g => ToHistory(g)).ToList();

        var request = new EvalRequest(reading.EquipmentId!, ts,
            new EvalReading(reading.MotorTemperatureC, reading.BatteryPercent, reading.VibrationIndex, reading.TaskDurationSeconds, reading.StopRetryCount),
            history);
        var response = await CallAsync(request, ct);
        return response is null ? new(false, null, 0, store.LastError) : new(true, response, 0, null);
    }

    private async Task<EvalResponse?> CallAsync(EvalRequest request, CancellationToken ct)
    {
        try
        {
            return await client.EvaluateAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            store.RecordFailure(ex.Message);
            log.LogWarning("Anomaly service unavailable ({Message}); telemetry is still recorded.", ex.Message);
            return null;
        }
    }

    private async Task<int> PersistAsync(int equipmentId, EvalResponse response, Dictionary<string, long> rowIds, DateTime ts, CancellationToken ct)
    {
        if (response.Results.Count == 0) return 0;
        var window = TimeSpan.FromSeconds(_opt.SuppressionSeconds);
        var since = ts - window;
        var recent = await db.AnomalyEvents.AsNoTracking()
            .Where(a => a.EquipmentId == equipmentId && a.DetectedAtUtc > since).ToListAsync(ct);

        var added = 0;
        foreach (var r in response.Results)
        {
            var last = recent.Where(a => a.MetricName == r.Metric && a.DetectionMethod == r.Method)
                .OrderByDescending(a => a.DetectedAtUtc).FirstOrDefault();
            if (!AnomalyPersistencePolicy.ShouldPersist(last?.DetectedAtUtc, last?.Severity, r.Severity, ts, window)) continue;

            db.AnomalyEvents.Add(new AnomalyEvent
            {
                EquipmentId = equipmentId,
                TelemetryEventId = rowIds.TryGetValue(r.Metric, out var id) ? id : null,
                DetectionMethod = r.Method, MetricName = r.Metric, ObservedValue = r.ObservedValue,
                BaselineValue = r.ThresholdValue ?? r.BaselineValue, Severity = r.Severity,
                Explanation = r.Explanation.Length > 500 ? r.Explanation[..500] : r.Explanation, DetectedAtUtc = ts
            });
            added++;
        }
        if (added > 0) await db.SaveChangesAsync(ct);
        return added;
    }

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    private static decimal? Val(IGrouping<DateTime, TelemetryEvent> g, string metric) =>
        g.FirstOrDefault(r => r.MetricName == metric)?.MetricValue;

    private static EvalReading ToReading(IGrouping<DateTime, TelemetryEvent> g) => new(Val(g, Metrics.MotorTemperatureC),
        Val(g, Metrics.BatteryPercent), Val(g, Metrics.VibrationIndex), Val(g, Metrics.TaskDurationSeconds), Val(g, Metrics.StopRetryCount));

    private static EvalHistoryItem ToHistory(IGrouping<DateTime, TelemetryEvent> g) => new(Utc(g.Key), Val(g, Metrics.MotorTemperatureC),
        Val(g, Metrics.BatteryPercent), Val(g, Metrics.VibrationIndex), Val(g, Metrics.TaskDurationSeconds), Val(g, Metrics.StopRetryCount));
}
