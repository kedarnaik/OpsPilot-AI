using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;
using WarehouseOps.Web.Incidents;

namespace WarehouseOps.Tests;

public class IncidentWorkflowTests
{
    public static IEnumerable<object[]> AllCombinations() =>
        from s in Enum.GetValues<IncidentStatus>() from a in Enum.GetValues<IncidentAction>() select new object[] { s, a };

    [Theory]
    [InlineData(IncidentStatus.Open, IncidentAction.Acknowledge, IncidentStatus.Acknowledged)]
    [InlineData(IncidentStatus.Acknowledged, IncidentAction.Investigate, IncidentStatus.Investigating)]
    [InlineData(IncidentStatus.Investigating, IncidentAction.Resolve, IncidentStatus.Resolved)]
    [InlineData(IncidentStatus.Resolved, IncidentAction.Close, IncidentStatus.Closed)]
    public void ValidTransitions_Advance(IncidentStatus from, IncidentAction action, IncidentStatus expected) =>
        Assert.Equal(expected, IncidentWorkflow.Next(from, action));

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void EveryOtherCombination_IsRejected(IncidentStatus from, IncidentAction action)
    {
        var valid = new[] { (IncidentStatus.Open, IncidentAction.Acknowledge), (IncidentStatus.Acknowledged, IncidentAction.Investigate),
            (IncidentStatus.Investigating, IncidentAction.Resolve), (IncidentStatus.Resolved, IncidentAction.Close) };
        if (valid.Contains((from, action))) Assert.NotNull(IncidentWorkflow.Next(from, action));
        else Assert.Null(IncidentWorkflow.Next(from, action));
    }

    [Fact]
    public void Closed_HasNoActionsAndNoComments()
    {
        Assert.Empty(IncidentWorkflow.Allowed(IncidentStatus.Closed));
        Assert.False(IncidentWorkflow.CanComment(IncidentStatus.Closed));
        Assert.True(IncidentWorkflow.CanComment(IncidentStatus.Resolved));
    }

    [Fact]
    public void Open_OnlyAllowsAcknowledge() =>
        Assert.Equal([IncidentAction.Acknowledge], IncidentWorkflow.Allowed(IncidentStatus.Open));

    [Theory]
    [InlineData(IncidentStatus.Open, true)] [InlineData(IncidentStatus.Acknowledged, true)] [InlineData(IncidentStatus.Investigating, true)]
    [InlineData(IncidentStatus.Resolved, false)] [InlineData(IncidentStatus.Closed, false)]
    public void ActiveStates(IncidentStatus s, bool active) => Assert.Equal(active, IncidentWorkflow.IsActive(s));
}

public class IncidentPolicyTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Cool = TimeSpan.FromSeconds(120);

    [Fact] public void BelowMinimumSeverity_DoesNothing() =>
        Assert.Equal(RecordDecision.NoAction, IncidentPolicy.Decide("WARNING", "CRITICAL", false, null, Now, Cool));

    [Fact] public void NoActiveIncident_Creates() =>
        Assert.Equal(RecordDecision.Create, IncidentPolicy.Decide("WARNING", "WARNING", false, null, Now, Cool));

    [Fact] public void ActiveIncident_IsUpdatedNotDuplicated() =>
        Assert.Equal(RecordDecision.UpdateExisting, IncidentPolicy.Decide("CRITICAL", "WARNING", true, null, Now, Cool));

    [Fact] public void RecentlyResolved_IsSuppressed() =>
        Assert.Equal(RecordDecision.SuppressedByCooldown, IncidentPolicy.Decide("WARNING", "WARNING", false, Now.AddSeconds(-30), Now, Cool));

    [Fact] public void ResolvedLongAgo_CreatesNewIncident() =>
        Assert.Equal(RecordDecision.Create, IncidentPolicy.Decide("WARNING", "WARNING", false, Now.AddSeconds(-120), Now, Cool));

    [Fact]
    public void Title_ListsUpToThreeDistinctMetrics()
    {
        var r = new[] { A("motorTemperatureC"), A("motorTemperatureC", "repeated-delay"), A("stopRetryCount"), A("taskDurationSeconds"), A("vibrationIndex") };
        Assert.Equal("AMR-004 WARNING: motor temperature, stops/retries, task duration", IncidentPolicy.Title("AMR-004", "WARNING", r));
    }

    [Fact]
    public void Description_IsBounded() =>
        Assert.True(IncidentPolicy.Description(Enumerable.Range(0, 20).Select(_ => A("motorTemperatureC", explanation: new string('x', 400)))).Length <= 1000);

    internal static DetectedAnomaly A(string metric, string method = "threshold", string severity = "WARNING", string explanation = "explained") =>
        new(metric, 80m, method, severity, 70m, null, null, explanation);
}

public class IncidentServiceTests
{
    private sealed class TestClock(DateTime start) : TimeProvider
    {
        public DateTime Now = start;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private static readonly DateTime T0 = new(2026, 9, 30, 10, 0, 0, DateTimeKind.Utc);

    private static (IncidentService Svc, WarehouseOpsDbContext Db, TestClock Clock) Create(IncidentOptions? opt = null)
    {
        var db = new WarehouseOpsDbContext(new DbContextOptionsBuilder<WarehouseOpsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Equipment.Add(new Equipment { Id = 4, ExternalReference = "AMR-004", Name = "AMR 004", CreatedAtUtc = T0 });
        db.SaveChanges();
        var clock = new TestClock(T0);
        return (new IncidentService(db, Options.Create(opt ?? new IncidentOptions()), clock, NullLogger<IncidentService>.Instance), db, clock);
    }

    private static IReadOnlyList<DetectedAnomaly> Warn() => [IncidentPolicyTests.A("motorTemperatureC"), IncidentPolicyTests.A("stopRetryCount")];
    private static IReadOnlyList<DetectedAnomaly> Crit() => [IncidentPolicyTests.A("motorTemperatureC", severity: "CRITICAL")];

    [Fact]
    public async Task Anomalies_CreateOneOpenIncidentWithAuditEntry()
    {
        var (svc, db, _) = Create();
        var change = await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);

        Assert.Equal(RecordDecision.Create, change.Decision);
        var inc = await db.Incidents.SingleAsync();
        Assert.Equal((IncidentStatus.Open, "WARNING", 1), (inc.Status, inc.Severity, inc.OccurrenceCount));
        Assert.Contains("AMR-004", inc.Title);
        var act = await db.IncidentActivities.SingleAsync();
        Assert.Equal((ActivityTypes.Created, "system", "OPEN"), (act.ActionType, act.Actor, act.ToStatus));
    }

    [Fact]
    public async Task NoAnomalies_CreateNothing()
    {
        var (svc, db, _) = Create();
        Assert.Equal(RecordDecision.NoAction, (await svc.RecordAnomaliesAsync(4, "AMR-004", [], T0, default)).Decision);
        Assert.Empty(db.Incidents);
    }

    [Fact]
    public async Task PersistentCondition_DoesNotCreateHundredsOfIncidents()
    {
        var (svc, db, clock) = Create();
        for (var i = 0; i < 200; i++) { clock.Now = T0.AddSeconds(i * 5); await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), clock.Now, default); }

        var inc = await db.Incidents.SingleAsync();
        Assert.Equal(200, inc.OccurrenceCount);
        Assert.Equal(1, await db.IncidentActivities.CountAsync()); // repeats are counted, not logged one by one
    }

    [Fact]
    public async Task HigherSeverity_EscalatesExistingIncident_AndIsAudited()
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        await svc.RecordAnomaliesAsync(4, "AMR-004", Crit(), T0.AddSeconds(5), default);
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0.AddSeconds(10), default); // does not downgrade

        var inc = await db.Incidents.SingleAsync();
        Assert.Equal("CRITICAL", inc.Severity);
        Assert.Single(await db.IncidentActivities.Where(a => a.ActionType == ActivityTypes.SeverityEscalated).ToListAsync());
    }

    [Fact]
    public async Task MinimumSeverityCritical_IgnoresWarnings()
    {
        var (svc, db, _) = Create(new IncidentOptions { MinSeverity = "CRITICAL" });
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        Assert.Empty(db.Incidents);
        await svc.RecordAnomaliesAsync(4, "AMR-004", Crit(), T0.AddSeconds(5), default);
        Assert.Single(db.Incidents);
    }

    [Fact]
    public async Task FullLifecycle_IsPersistedStepByStep()
    {
        var (svc, db, clock) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;

        clock.Now = T0.AddMinutes(1);
        Assert.Equal(IncidentOutcome.Ok, (await svc.ApplyAsync(id, IncidentAction.Acknowledge, "sam", null, default)).Outcome);
        Assert.Equal(IncidentOutcome.Ok, (await svc.AddCommentAsync(id, "sam", "Checking the cooling fan", default)).Outcome);
        Assert.Equal(IncidentOutcome.Ok, (await svc.ApplyAsync(id, IncidentAction.Investigate, "sam", "Started", default)).Outcome);
        Assert.Equal(IncidentOutcome.Ok, (await svc.ApplyAsync(id, IncidentAction.Resolve, "sam", "Fan cleared", default)).Outcome);
        Assert.Equal(IncidentOutcome.Ok, (await svc.ApplyAsync(id, IncidentAction.Close, "sam", null, default)).Outcome);

        var inc = await db.Incidents.SingleAsync();
        Assert.Equal(IncidentStatus.Closed, inc.Status);
        Assert.Equal("sam", inc.AcknowledgedBy);
        Assert.Equal("Fan cleared", inc.ResolutionNotes);
        Assert.NotNull(inc.ResolvedAtUtc); Assert.NotNull(inc.ClosedAtUtc);

        var types = (await db.IncidentActivities.OrderBy(a => a.Id).ToListAsync()).Select(a => a.ActionType).ToList();
        Assert.Equal([ActivityTypes.Created, ActivityTypes.Acknowledged, ActivityTypes.CommentAdded, ActivityTypes.InvestigationStarted,
            ActivityTypes.Resolved, ActivityTypes.Closed], types);
        var ack = await db.IncidentActivities.SingleAsync(a => a.ActionType == ActivityTypes.Acknowledged);
        Assert.Equal(("OPEN", "ACKNOWLEDGED"), (ack.FromStatus, ack.ToStatus));
    }

    [Theory]
    [InlineData(IncidentAction.Investigate)] [InlineData(IncidentAction.Resolve)] [InlineData(IncidentAction.Close)]
    public async Task InvalidTransition_IsRejectedAndLeavesNoTrace(IncidentAction action)
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;

        var r = await svc.ApplyAsync(id, action, "sam", "notes", default);

        Assert.Equal(IncidentOutcome.InvalidTransition, r.Outcome);
        Assert.Equal(["acknowledge"], r.Allowed);
        Assert.Equal(IncidentStatus.Open, (await db.Incidents.SingleAsync()).Status);
        Assert.Equal(1, await db.IncidentActivities.CountAsync());
    }

    [Fact]
    public async Task Resolve_RequiresNotes()
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;
        await svc.ApplyAsync(id, IncidentAction.Acknowledge, null, null, default);
        await svc.ApplyAsync(id, IncidentAction.Investigate, null, null, default);

        Assert.Equal(IncidentOutcome.Invalid, (await svc.ApplyAsync(id, IncidentAction.Resolve, "sam", "   ", default)).Outcome);
        Assert.Equal(IncidentStatus.Investigating, (await db.Incidents.SingleAsync()).Status);
    }

    [Fact]
    public async Task DefaultActorIsOperator_AndOverlongActorIsRejected()
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;

        Assert.Equal(IncidentOutcome.Invalid, (await svc.ApplyAsync(id, IncidentAction.Acknowledge, new string('a', 65), null, default)).Outcome);
        await svc.ApplyAsync(id, IncidentAction.Acknowledge, null, null, default);
        Assert.Equal("operator", (await db.Incidents.SingleAsync()).AcknowledgedBy);
    }

    [Fact]
    public async Task Comments_NeedText_AndAreBlockedOnClosedIncidents()
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;
        Assert.Equal(IncidentOutcome.Invalid, (await svc.AddCommentAsync(id, "sam", " ", default)).Outcome);

        foreach (var a in new[] { IncidentAction.Acknowledge, IncidentAction.Investigate, IncidentAction.Resolve, IncidentAction.Close })
            await svc.ApplyAsync(id, a, "sam", "done", default);
        Assert.Equal(IncidentOutcome.InvalidTransition, (await svc.AddCommentAsync(id, "sam", "late note", default)).Outcome);
    }

    [Fact]
    public async Task UnknownIncident_IsNotFound()
    {
        var (svc, _, _) = Create();
        Assert.Equal(IncidentOutcome.NotFound, (await svc.ApplyAsync(999, IncidentAction.Acknowledge, null, null, default)).Outcome);
        Assert.Equal(IncidentOutcome.NotFound, (await svc.AddCommentAsync(999, null, "x", default)).Outcome);
    }

    [Fact]
    public async Task AfterResolution_CooldownSuppressesImmediateReopen_ThenAllowsNewIncident()
    {
        var (svc, db, clock) = Create(new IncidentOptions { CooldownSeconds = 120 });
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var id = (await db.Incidents.SingleAsync()).Id;
        clock.Now = T0.AddMinutes(1);
        foreach (var a in new[] { IncidentAction.Acknowledge, IncidentAction.Investigate, IncidentAction.Resolve })
            await svc.ApplyAsync(id, a, "sam", "ok", default);

        clock.Now = T0.AddMinutes(1).AddSeconds(30);
        Assert.Equal(RecordDecision.SuppressedByCooldown, (await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), clock.Now, default)).Decision);
        Assert.Equal(1, await db.Incidents.CountAsync());

        clock.Now = T0.AddMinutes(1).AddSeconds(125);
        Assert.Equal(RecordDecision.Create, (await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), clock.Now, default)).Decision);
        Assert.Equal(2, await db.Incidents.CountAsync());
    }

    [Fact]
    public async Task IncidentsAreTrackedPerEquipment()
    {
        var (svc, db, _) = Create();
        db.Equipment.Add(new Equipment { Id = 2, ExternalReference = "AMR-002", Name = "AMR 002", CreatedAtUtc = T0 });
        await db.SaveChangesAsync();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        await svc.RecordAnomaliesAsync(2, "AMR-002", Warn(), T0, default);
        Assert.Equal(2, await db.Incidents.CountAsync());
    }

    [Fact]
    public async Task OperatorActions_DoNotTouchEquipmentRecords()
    {
        var (svc, db, _) = Create();
        await svc.RecordAnomaliesAsync(4, "AMR-004", Warn(), T0, default);
        var before = await db.Equipment.AsNoTracking().SingleAsync();
        var id = (await db.Incidents.SingleAsync()).Id;
        foreach (var a in new[] { IncidentAction.Acknowledge, IncidentAction.Investigate, IncidentAction.Resolve, IncidentAction.Close })
            await svc.ApplyAsync(id, a, "sam", "x", default);
        var after = await db.Equipment.AsNoTracking().SingleAsync();
        Assert.Equal((before.OperationalStatus, before.TelemetrySource, before.Name), (after.OperationalStatus, after.TelemetrySource, after.Name));
    }
}
