using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Telemetry;

/// <summary>
/// Generates SYNTHETIC readings for an explicit scenario. Values are illustrative simulation
/// assumptions; motor temperature and vibration are not openTCS data.
/// </summary>
public class TelemetrySimulator(int seed)
{
    private readonly Random _rng = new(seed);
    private decimal _battery = 70m + (seed % 25);
    private bool _charging;

    public TelemetryReading Next(string equipmentId, Scenario scenario, DateTimeOffset now)
    {
        var (temp, vib, dur, stops, status, drain) = scenario switch
        {
            Scenario.Warning => (72m, 0.60m, 190m, 3, OperationalStatus.Warning, 0.30m),
            Scenario.Fault => (92m, 1.10m, 320m, 8, OperationalStatus.Fault, 0.40m),
            _ => (45m, 0.25m, 120m, 0, OperationalStatus.Normal, 0.15m)
        };

        UpdateBattery(drain);
        return new TelemetryReading(
            equipmentId, now.ToUniversalTime(), TelemetrySources.Synthetic,
            Round(temp + Jitter(3m)),
            Round(_battery),
            Round(Math.Max(0m, vib + Jitter(vib * 0.2m))),
            decimal.Round(Math.Max(0m, dur + Jitter(dur * 0.08m))),
            stops + (scenario == Scenario.Normal ? (_rng.Next(20) == 0 ? 1 : 0) : _rng.Next(0, 2)),
            status.ToString().ToUpperInvariant());
    }

    private void UpdateBattery(decimal drain)
    {
        if (_charging) { _battery += 5m; if (_battery >= 90m) { _battery = 90m; _charging = false; } }
        else { _battery -= drain; if (_battery < 20m) _charging = true; }
        _battery = Math.Clamp(_battery, 0m, 100m);
    }

    private decimal Jitter(decimal amplitude) => (decimal)(_rng.NextDouble() * 2 - 1) * amplitude;
    private static decimal Round(decimal v) => decimal.Round(v, 2);
}
