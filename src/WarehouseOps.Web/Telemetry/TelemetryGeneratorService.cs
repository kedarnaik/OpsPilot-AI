using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Data;

namespace WarehouseOps.Web.Telemetry;

public class TelemetryOptions
{
    public const string Section = "Telemetry";
    public bool GeneratorEnabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 5;
    public int RetentionHours { get; set; } = 24;
}

/// <summary>Emits synthetic telemetry every interval for equipment whose source is synthetic. Cancellable; no retry loops.</summary>
public class TelemetryGeneratorService(
    IServiceScopeFactory scopes, ScenarioState scenarios, IOptions<TelemetryOptions> options,
    TimeProvider clock, ILogger<TelemetryGeneratorService> log) : BackgroundService
{
    private readonly Dictionary<string, TelemetrySimulator> _sims = new();
    private DateTimeOffset _lastPrune = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opt = options.Value;
        if (!opt.GeneratorEnabled) { log.LogInformation("Telemetry generator disabled by configuration."); return; }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, opt.IntervalSeconds)), clock);
        log.LogInformation("Telemetry generator started (interval {Seconds}s, synthetic source).", opt.IntervalSeconds);
        try
        {
            do { await TickAsync(opt, stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    private async Task TickAsync(TelemetryOptions opt, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WarehouseOpsDbContext>();
            var now = clock.GetUtcNow();
            var assets = await db.Equipment.Where(e => e.TelemetrySource == TelemetrySources.Synthetic)
                .Select(e => new { e.Id, e.ExternalReference }).ToListAsync(ct);

            foreach (var a in assets)
            {
                if (!_sims.TryGetValue(a.ExternalReference, out var sim))
                    _sims[a.ExternalReference] = sim = new TelemetrySimulator(StableSeed(a.ExternalReference));
                var reading = sim.Next(a.ExternalReference, scenarios.Get(a.ExternalReference), now);
                var errors = TelemetryValidator.Validate(reading, now);
                if (errors.Count > 0)
                {
                    log.LogError("Generator produced invalid reading for {Id}: {Errors}", a.ExternalReference, errors);
                    continue;
                }

                db.TelemetryEvents.AddRange(TelemetryIngestService.BuildRows(a.Id, reading));
                TelemetryValidator.TryParseStatus(reading.OperationalStatus, out var status);
                await db.Equipment.Where(e => e.Id == a.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(e => e.OperationalStatus, status), ct);
            }
            await db.SaveChangesAsync(ct);

            // Detection runs after telemetry is safely stored. If the detector is down, skip the rest of this tick.
            var evaluator = scope.ServiceProvider.GetRequiredService<AnomalyEvaluationService>();
            foreach (var a in assets)
            {
                var outcome = await evaluator.EvaluateLatestAsync(a.Id, a.ExternalReference, ct);
                if (!outcome.DetectorAvailable) break;
            }

            if (now - _lastPrune > TimeSpan.FromHours(1))
            {
                _lastPrune = now;
                var cutoff = now.UtcDateTime.AddHours(-opt.RetentionHours);
                var removed = await db.TelemetryEvents.Where(t => t.TimestampUtc < cutoff).ExecuteDeleteAsync(ct);
                if (removed > 0)
                    log.LogInformation("Retention: removed {Count} telemetry rows older than {Hours} h.", removed, opt.RetentionHours);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // Database down etc.: log and try again on the next tick; never crash the host.
            log.LogWarning(ex, "Telemetry tick failed; will retry at next interval.");
        }
    }

    private static int StableSeed(string s)
    {
        unchecked { var h = 17; foreach (var c in s) h = h * 31 + c; return Math.Abs(h); }
    }
}
