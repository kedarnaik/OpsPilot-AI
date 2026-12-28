using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpsPilot.Web.Anomalies;
using OpsPilot.Web.Data;
using OpsPilot.Web.Domain;
using OpsPilot.Web.Incidents;
using OpsPilot.Web.Telemetry;

namespace OpsPilot.Tests;

/// <summary>Runs the Fault Replay contract files through the production incident and anomaly services.</summary>
public class ReplayContractTests
{
    private static readonly DateTime T0 = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public record Transition(string From, string Action, bool Allowed, string Next);
    public record CommentRule(string From, bool Allowed);
    public record TransitionTable(List<Transition> Transitions, List<CommentRule> Comments);
    public record Stored(int Second, string Metric, string Severity);
    public record Detection(int Second, string Metric, string Severity, decimal Value, decimal Limit);
    public record ExpectedRun(string Fixture, int WarningC, int QualifyingEvaluations, int IncidentsOpened, string PeakSeverity,
        List<Stored> StoredEvidence, List<Detection> Detections);
    public record ExpectedResults(string Vehicle, List<ExpectedRun> Runs);
    public record Sample(int Second, decimal? MotorTemperatureC, decimal? StopRetryCount);
    public record FixtureVehicle(string Id, List<Sample> Samples);
    public record Fixture(List<FixtureVehicle> Vehicles);

    private static T Load<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "replay", file)), Json)!;

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = T0;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    /// <summary>Answers as the Python service would, using results the Python tests check against the real rules.</summary>
    private sealed class Detector(Func<EvalRequest, List<DetectedAnomaly>> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = (await request.Content!.ReadFromJsonAsync<EvalRequest>(Json, ct))!;
            var results = respond(body);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new EvalResponse(body.EquipmentId, body.TimestampUtc, results.Count > 0, results, [], [], "test", ""), options: Json) };
        }
    }

    private static OpsPilotDbContext NewDb()
    {
        var db = new OpsPilotDbContext(new DbContextOptionsBuilder<OpsPilotDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        for (var i = 1; i <= 5; i++) db.Equipment.Add(new Equipment { Id = i, ExternalReference = $"AMR-00{i}", Name = $"AMR 00{i}", CreatedAtUtc = T0 });
        db.SaveChanges();
        return db;
    }

    private static IncidentService Incidents(OpsPilotDbContext db, Clock clock) =>
        new(db, Options.Create(new IncidentOptions()), clock, NullLogger<IncidentService>.Instance);

    private static DetectedAnomaly Anomaly(string metric, string severity = "WARNING") =>
        new(metric, 80m, "threshold", severity, 70m, null, null, "explained");

    private static async Task<long> IncidentIn(OpsPilotDbContext db, IncidentStatus status)
    {
        var incident = new Incident { EquipmentId = 4, Title = "t", Status = status, CreatedAtUtc = T0, UpdatedAtUtc = T0, LastOccurrenceAtUtc = T0 };
        db.Incidents.Add(incident);
        await db.SaveChangesAsync();
        return incident.Id;
    }

    public static TheoryData<string, string, bool, string> Transitions()
    {
        var data = new TheoryData<string, string, bool, string>();
        foreach (var t in Load<TransitionTable>("transitions.json").Transitions) data.Add(t.From, t.Action, t.Allowed, t.Next);
        return data;
    }

    public static TheoryData<string, bool> CommentRules()
    {
        var data = new TheoryData<string, bool>();
        foreach (var c in Load<TransitionTable>("transitions.json").Comments) data.Add(c.From, c.Allowed);
        return data;
    }

    [Fact]
    public void Table_CoversEveryPairOnce()
    {
        var table = Load<TransitionTable>("transitions.json");
        var pairs = from s in Enum.GetValues<IncidentStatus>() from a in Enum.GetValues<IncidentAction>()
                    select (IncidentWorkflow.Name(s), IncidentWorkflow.Name(a));
        Assert.Equal(pairs.Order(), table.Transitions.Select(t => (t.From, t.Action)).Order());
        Assert.Equal((4, 16), (table.Transitions.Count(t => t.Allowed), table.Transitions.Count(t => !t.Allowed)));
        Assert.Equal(Enum.GetValues<IncidentStatus>().Select(IncidentWorkflow.Name).Order(), table.Comments.Select(c => c.From).Order());
    }

    [Theory]
    [MemberData(nameof(Transitions))]
    public async Task ApplyAsync_FollowsTheSharedTable(string from, string action, bool allowed, string next)
    {
        using var db = NewDb();
        var id = await IncidentIn(db, Enum.Parse<IncidentStatus>(from, true));

        var result = await Incidents(db, new Clock()).ApplyAsync(id, Enum.Parse<IncidentAction>(action, true), "Tester", "a note", default);

        Assert.Equal(allowed ? IncidentOutcome.Ok : IncidentOutcome.InvalidTransition, result.Outcome);
        Assert.Equal(next, IncidentWorkflow.Name((await db.Incidents.AsNoTracking().SingleAsync()).Status));
        Assert.Equal(allowed ? 1 : 0, await db.IncidentActivities.CountAsync());
    }

    [Theory]
    [MemberData(nameof(CommentRules))]
    public async Task AddCommentAsync_FollowsTheSharedTable(string from, bool allowed)
    {
        using var db = NewDb();
        var id = await IncidentIn(db, Enum.Parse<IncidentStatus>(from, true));

        var result = await Incidents(db, new Clock()).AddCommentAsync(id, "Tester", "seen", default);

        Assert.Equal(allowed ? IncidentOutcome.Ok : IncidentOutcome.InvalidTransition, result.Outcome);
        Assert.Equal(from, IncidentWorkflow.Name((await db.Incidents.AsNoTracking().SingleAsync()).Status));
        Assert.Equal(allowed ? 1 : 0, await db.IncidentActivities.CountAsync());
    }

    [Theory]
    [InlineData("motor-fault", 70)]
    [InlineData("motor-fault", 65)]
    [InlineData("alert-storm", 70)]
    [InlineData("alert-storm", 65)]
    public async Task Recording_StoresTheExpectedEvidenceInOneIncident(string fixtureId, int warningC)
    {
        var results = Load<ExpectedResults>("expected.json");
        var expected = results.Runs.Single(r => r.Fixture == fixtureId && r.WarningC == warningC);
        var vehicles = Load<Fixture>($"{fixtureId}.json").Vehicles;
        using var db = NewDb();
        var clock = new Clock();
        using var http = new HttpClient(new Detector(req => req.EquipmentId != results.Vehicle ? [] :
            [.. expected.Detections.Where(d => T0.AddSeconds(d.Second) == req.TimestampUtc)
                .Select(d => new DetectedAnomaly(d.Metric, d.Value, "threshold", d.Severity, d.Limit, null, null, "explained"))]))
        { BaseAddress = new Uri("http://detector.test/") };
        var service = new AnomalyEvaluationService(db, new AnomalyClient(http), new AnomalyStatusStore(), Incidents(db, clock),
            Options.Create(new AnomalyOptions()), clock, NullLogger<AnomalyEvaluationService>.Instance);

        for (var i = 0; i < vehicles[0].Samples.Count; i++)
        {
            foreach (var vehicle in vehicles)
            {
                var sample = vehicle.Samples[i];
                var equipment = await db.Equipment.SingleAsync(e => e.ExternalReference == vehicle.Id);
                clock.Now = T0.AddSeconds(sample.Second);
                foreach (var (metric, value) in new[] { (Metrics.MotorTemperatureC, sample.MotorTemperatureC), (Metrics.StopRetryCount, sample.StopRetryCount) })
                    if (value is not null) db.TelemetryEvents.Add(new TelemetryEvent { EquipmentId = equipment.Id, TimestampUtc = clock.Now, MetricName = metric, MetricValue = value.Value });
                await db.SaveChangesAsync();
                Assert.True((await service.EvaluateLatestAsync(equipment.Id, vehicle.Id, default)).DetectorAvailable);
            }
        }

        var stored = await db.AnomalyEvents.AsNoTracking().OrderBy(a => a.DetectedAtUtc).ToListAsync();
        Assert.Equal(expected.StoredEvidence, stored.Select(a => new Stored((int)(a.DetectedAtUtc - T0).TotalSeconds, a.MetricName, a.Severity)));
        Assert.All(stored, a => Assert.Equal(4, a.EquipmentId));
        var incident = await db.Incidents.AsNoTracking().SingleAsync();
        Assert.Equal((1, expected.QualifyingEvaluations, expected.PeakSeverity), (expected.IncidentsOpened, incident.OccurrenceCount, incident.Severity));
        Assert.Equal(expected.PeakSeverity == "CRITICAL" ? 1 : 0, await db.IncidentActivities.CountAsync(a => a.ActionType == ActivityTypes.SeverityEscalated));
    }

    [Fact]
    public async Task DifferentMetric_JoinsTheSameVehiclesIncident_ButAnotherVehicleGetsItsOwn()
    {
        using var db = NewDb();
        var svc = Incidents(db, new Clock());
        var first = await svc.RecordAnomaliesAsync(4, "AMR-004", [Anomaly(Metrics.MotorTemperatureC)], T0, default);
        var second = await svc.RecordAnomaliesAsync(4, "AMR-004", [Anomaly(Metrics.StopRetryCount)], T0, default);
        var other = await svc.RecordAnomaliesAsync(2, "AMR-002", [Anomaly(Metrics.StopRetryCount)], T0, default);

        Assert.Equal((RecordDecision.UpdateExisting, first.IncidentId), (second.Decision, second.IncidentId));
        Assert.Equal(RecordDecision.Create, other.Decision);
        Assert.NotEqual(first.IncidentId, other.IncidentId);
        Assert.Equal([2, 1], await db.Incidents.OrderBy(i => i.Id).Select(i => i.OccurrenceCount).ToListAsync());
    }

    [Fact]
    public async Task SeveralResultsInOneEvaluation_CountOnce()
    {
        using var db = NewDb();
        await Incidents(db, new Clock()).RecordAnomaliesAsync(4, "AMR-004", [Anomaly(Metrics.MotorTemperatureC), Anomaly(Metrics.StopRetryCount)], T0, default);
        Assert.Equal(1, (await db.Incidents.SingleAsync()).OccurrenceCount);
    }

    [Theory]
    [InlineData(119, RecordDecision.SuppressedByCooldown)]
    [InlineData(120, RecordDecision.Create)]
    public async Task Cooldown_RunsFromResolution_EvenWhenClosedLater(int secondsAfterResolution, RecordDecision expected)
    {
        using var db = NewDb();
        var clock = new Clock();
        var svc = Incidents(db, clock);
        var id = await IncidentIn(db, IncidentStatus.Investigating);
        await svc.ApplyAsync(id, IncidentAction.Resolve, null, "fixed", default);
        clock.Now = T0.AddSeconds(100);
        await svc.ApplyAsync(id, IncidentAction.Close, null, null, default);
        clock.Now = T0.AddSeconds(secondsAfterResolution);

        Assert.Equal(expected, (await svc.RecordAnomaliesAsync(4, "AMR-004", [Anomaly(Metrics.MotorTemperatureC)], clock.Now, default)).Decision);
    }
}
