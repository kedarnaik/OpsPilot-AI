using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;
using WarehouseOps.Web.Telemetry;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Web.Dashboard;

public record TransportInfo(string Mode, string Label, bool Reachable, string? Detail);

/// <summary>Null KPI values mean "Unavailable / not connected"; the UI must not invent a number.</summary>
public record Kpis(int TotalEquipment, int ActiveEquipment, int? ActiveTransportOrders, int? CompletedOrders,
    int? ActiveIncidents, int? Anomalies);

public record VehicleView(string EquipmentId, string Name, string OperationalStatus, DateTime? LastTelemetryUtc,
    double? AgeSeconds, bool IsStale, string TelemetrySource, string TelemetrySourceLabel, string Scenario,
    string? Position, string? VehicleState, string? AssignedOrder, string? TransportSource,
    string AnomalyStatus, IReadOnlyList<ActiveAnomaly> ActiveAnomalies, long? OpenIncidentId);

public record OrderView(string OrderId, string? Vehicle, string State, string Bucket, string Source);

public record DetectorInfo(bool Healthy, DateTime? LastSuccessUtc, string? LastError);

public record SummaryResponse(DateTime GeneratedAtUtc, TransportInfo Transport, DetectorInfo Detector, Kpis Kpis, TaskCounts? TransportTasks,
    IReadOnlyList<VehicleView> Vehicles, IReadOnlyList<WarehouseLocation> Locations, IReadOnlyList<OrderView> Orders,
    IReadOnlyList<string> Notes);

public class DashboardService(WarehouseOpsDbContext db, ITransportSystemAdapter transport, ScenarioState scenarios,
    AnomalyStatusStore anomalies, TimeProvider clock, ILogger<DashboardService> log)
{
    private static readonly TimeSpan LookBack = TimeSpan.FromHours(1);

    public async Task<SummaryResponse> GetSummaryAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var notes = new List<string>();

        var equipment = await db.Equipment.AsNoTracking().OrderBy(e => e.ExternalReference).ToListAsync(ct);
        var since = now.UtcDateTime - LookBack;
        var last = await db.TelemetryEvents.AsNoTracking().Where(t => t.TimestampUtc > since)
            .GroupBy(t => t.EquipmentId).Select(g => new { g.Key, Last = g.Max(t => t.TimestampUtc) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);

        var status = await transport.GetStatusAsync(ct);
        IReadOnlyList<VehicleSnapshot> vehicles = [];
        IReadOnlyList<TransportOrderSnapshot> orders = [];
        var transportOk = status.Reachable;
        if (transportOk)
        {
            try
            {
                vehicles = await transport.GetVehiclesAsync(ct);
                orders = await transport.GetTransportOrdersAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                log.LogWarning(ex, "Transport adapter query failed.");
                transportOk = false;
                notes.Add("Transport data could not be read; showing Unavailable.");
            }
        }
        if (transport.Mode == AdapterMode.Demo)
            notes.Add("DEMO MODE: transport data is simulated by the built-in demo adapter, not openTCS.");

        // One active incident per equipment (deduplicated); the newest wins if data ever holds more.
        var activeRows = await db.Incidents.AsNoTracking()
            .Where(i => i.Status == IncidentStatus.Open || i.Status == IncidentStatus.Acknowledged || i.Status == IncidentStatus.Investigating)
            .Select(i => new { i.Id, i.EquipmentId }).ToListAsync(ct);
        var activeIncidents = activeRows.GroupBy(r => r.EquipmentId).ToDictionary(g => g.Key, g => (long?)g.Max(r => r.Id));

        var views = equipment.Select(e =>
        {
            DateTime? lastTs = last.TryGetValue(e.Id, out var l) ? DateTime.SpecifyKind(l, DateTimeKind.Utc) : null;
            var v = vehicles.FirstOrDefault(x => x.VehicleId == e.ExternalReference);
            var order = orders.FirstOrDefault(o => o.Vehicle == e.ExternalReference && DashboardAggregator.Classify(o.State) == TaskBucket.Active);
            return new VehicleView(e.ExternalReference, e.Name, e.OperationalStatus.ToString(), lastTs,
                lastTs is null ? null : Math.Round((now.UtcDateTime - lastTs.Value).TotalSeconds, 1),
                DashboardAggregator.IsStale(lastTs, now), e.TelemetrySource,
                DataSourceClassifier.Classify(e.TelemetrySource).Label, scenarios.Get(e.ExternalReference).ToString(),
                v?.Position, v?.State, order?.OrderId, order?.Source ?? v?.Source,
                anomalies.StatusFor(e.ExternalReference, now.UtcDateTime, DashboardAggregator.StaleAfter),
                anomalies.ActiveFor(e.ExternalReference, now.UtcDateTime, DashboardAggregator.StaleAfter),
                activeIncidents.TryGetValue(e.Id, out var incidentId) ? incidentId : null);
        }).ToList();

        var anomalyCount = await db.AnomalyEvents.CountAsync(a => a.DetectedAtUtc > since, ct);
        if (!anomalies.DetectorHealthy) notes.Add("Anomaly detection service is not responding; anomaly status shows Unavailable.");

        var counts = transportOk ? DashboardAggregator.Count(orders) : null;
        var kpis = new Kpis(equipment.Count,
            DashboardAggregator.CountActive(views.Select(v => (v.OperationalStatus, v.LastTelemetryUtc)), now),
            counts?.Active, counts?.Completed, activeRows.Count, anomalyCount);

        return new SummaryResponse(now.UtcDateTime,
            new TransportInfo(status.Mode.ToString().ToUpperInvariant(), status.Label, transportOk, status.Detail),
            new DetectorInfo(anomalies.DetectorHealthy, anomalies.LastSuccessUtc, anomalies.LastError), kpis, counts, views, transport.Locations,
            orders.Select(o => new OrderView(o.OrderId, o.Vehicle, o.State, DashboardAggregator.Classify(o.State).ToString(), o.Source)).ToList(),
            notes);
    }
}
