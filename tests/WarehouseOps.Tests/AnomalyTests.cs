using WarehouseOps.Web.Anomalies;

namespace WarehouseOps.Tests;

public class AnomalyPersistencePolicyTests
{
    private static readonly DateTime T0 = new(2026, 9, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    [Fact]
    public void FirstOccurrence_IsPersisted() =>
        Assert.True(AnomalyPersistencePolicy.ShouldPersist(null, null, "WARNING", T0, Window));

    [Fact]
    public void RepeatWithinWindow_IsSuppressed() =>
        Assert.False(AnomalyPersistencePolicy.ShouldPersist(T0, "WARNING", "WARNING", T0.AddSeconds(5), Window));

    [Fact]
    public void RepeatAtOrAfterWindow_IsPersistedAgain() =>
        Assert.True(AnomalyPersistencePolicy.ShouldPersist(T0, "WARNING", "WARNING", T0.AddSeconds(60), Window));

    [Fact]
    public void EscalationWithinWindow_IsAlwaysPersisted() =>
        Assert.True(AnomalyPersistencePolicy.ShouldPersist(T0, "WARNING", "CRITICAL", T0.AddSeconds(5), Window));

    [Fact]
    public void DeEscalationWithinWindow_IsSuppressed() =>
        Assert.False(AnomalyPersistencePolicy.ShouldPersist(T0, "CRITICAL", "WARNING", T0.AddSeconds(5), Window));

    [Fact]
    public void ContinuousCondition_YieldsBoundedRecords()
    {
        // A condition present on every 5 s tick for one hour must not create 720 rows.
        DateTime? last = null; string? lastSev = null; var stored = 0;
        for (var s = 0; s < 3600; s += 5)
        {
            var now = T0.AddSeconds(s);
            if (!AnomalyPersistencePolicy.ShouldPersist(last, lastSev, "WARNING", now, Window)) continue;
            stored++; last = now; lastSev = "WARNING";
        }
        Assert.Equal(60, stored);
    }
}

public class AnomalyStatusStoreTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(15);

    [Fact]
    public void NoResultYet_IsUnavailable()
    {
        var s = new AnomalyStatusStore();
        Assert.Equal("Unavailable", s.StatusFor("AMR-001", Now, MaxAge));
        Assert.False(s.DetectorHealthy);
    }

    [Fact]
    public void EmptyResult_IsNone_AndCriticalDominatesWarning()
    {
        var s = new AnomalyStatusStore();
        s.Record("AMR-001", [], Now);
        s.Record("AMR-004", [new("motorTemperatureC", "threshold", "WARNING"), new("stopRetryCount", "threshold", "CRITICAL")], Now);
        Assert.Equal("None", s.StatusFor("AMR-001", Now, MaxAge));
        Assert.Equal("CRITICAL", s.StatusFor("AMR-004", Now, MaxAge));
        Assert.True(s.DetectorHealthy);
    }

    [Fact]
    public void OldResult_BecomesUnavailable_NotAStaleAllClear()
    {
        var s = new AnomalyStatusStore();
        s.Record("AMR-001", [], Now);
        Assert.Equal("Unavailable", s.StatusFor("AMR-001", Now.AddSeconds(16), MaxAge));
        Assert.Empty(s.ActiveFor("AMR-001", Now.AddSeconds(16), MaxAge));
    }

    [Fact]
    public void Failure_MarksDetectorUnhealthyUntilNextSuccess()
    {
        var s = new AnomalyStatusStore();
        s.Record("AMR-001", [], Now);
        s.RecordFailure("connection refused");
        Assert.False(s.DetectorHealthy);
        Assert.Equal("connection refused", s.LastError);
        s.Record("AMR-001", [], Now.AddSeconds(5));
        Assert.True(s.DetectorHealthy);
        Assert.Null(s.LastError);
    }
}
