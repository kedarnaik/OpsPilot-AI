using WarehouseOps.Web.Dashboard;
using WarehouseOps.Web.Telemetry;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Tests;

public class TelemetryValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 10, 0, 0, TimeSpan.Zero);

    private static TelemetryReading Valid() => new("AMR-004", Now, "synthetic-telemetry", 82m, 62m, 0.76m, 195m, 4m, "WARNING");

    [Fact]
    public void ValidReading_HasNoErrors() => Assert.Empty(TelemetryValidator.Validate(Valid(), Now));

    [Fact]
    public void NullBody_IsRejected() => Assert.NotEmpty(TelemetryValidator.Validate(null, Now));

    [Theory]
    [InlineData(-30)] [InlineData(250)]
    public void TemperatureOutOfRange_IsRejected(int t) =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { MotorTemperatureC = t }, Now), e => e.Contains("motorTemperatureC"));

    [Theory]
    [InlineData(-1)] [InlineData(100.5)]
    public void BatteryOutOfRange_IsRejected(double b) =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { BatteryPercent = (decimal)b }, Now), e => e.Contains("batteryPercent"));

    [Fact]
    public void MissingMetric_IsRejected() =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { VibrationIndex = null }, Now), e => e.Contains("vibrationIndex is required"));

    [Fact]
    public void FractionalStopRetryCount_IsRejected() =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { StopRetryCount = 2.5m }, Now), e => e.Contains("whole number"));

    [Fact]
    public void FutureTimestamp_IsRejected() =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { TimestampUtc = Now.AddMinutes(10) }, Now), e => e.Contains("future"));

    [Fact]
    public void NonUtcTimestamp_IsRejected() =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { TimestampUtc = new DateTimeOffset(Now.DateTime, TimeSpan.FromHours(2)) }, Now), e => e.Contains("UTC"));

    [Theory]
    [InlineData("OFFLINE")] [InlineData("BROKEN")] [InlineData(null)]
    public void InvalidStatus_IsRejected(string? s) =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { OperationalStatus = s }, Now), e => e.Contains("operationalStatus"));

    [Fact]
    public void MissingEquipmentId_IsRejected() =>
        Assert.Contains(TelemetryValidator.Validate(Valid() with { EquipmentId = " " }, Now), e => e.Contains("equipmentId"));
}

public class TelemetrySimulatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Scenario.Normal, "NORMAL")] [InlineData(Scenario.Warning, "WARNING")] [InlineData(Scenario.Fault, "FAULT")]
    public void EveryScenario_ProducesValidReadingWithMatchingStatus(Scenario sc, string status)
    {
        var sim = new TelemetrySimulator(42);
        for (var i = 0; i < 500; i++)
        {
            var r = sim.Next("AMR-001", sc, Now);
            Assert.Empty(TelemetryValidator.Validate(r, Now));
            Assert.Equal(status, r.OperationalStatus);
            Assert.Equal(TelemetrySources.Synthetic, r.Source);
        }
    }

    [Fact]
    public void SameSeed_GivesSameSequence()
    {
        var a = new TelemetrySimulator(7); var b = new TelemetrySimulator(7);
        for (var i = 0; i < 20; i++) Assert.Equal(a.Next("X", Scenario.Warning, Now), b.Next("X", Scenario.Warning, Now));
    }

    [Fact]
    public void Scenarios_AreOrderedByTemperature()
    {
        var n = new TelemetrySimulator(1).Next("X", Scenario.Normal, Now).MotorTemperatureC;
        var w = new TelemetrySimulator(1).Next("X", Scenario.Warning, Now).MotorTemperatureC;
        var f = new TelemetrySimulator(1).Next("X", Scenario.Fault, Now).MotorTemperatureC;
        Assert.True(n < w && w < f);
    }

    [Fact]
    public void Battery_StaysInRangeOverLongRun()
    {
        var sim = new TelemetrySimulator(3);
        for (var i = 0; i < 5000; i++) { var b = sim.Next("X", Scenario.Fault, Now).BatteryPercent!.Value; Assert.InRange(b, 0m, 100m); }
    }

    [Fact]
    public void ScenarioState_DefaultsToNormalAndParsesNames()
    {
        var s = new ScenarioState();
        Assert.Equal(Scenario.Normal, s.Get("AMR-004"));
        s.Set("AMR-004", Scenario.Fault);
        Assert.Equal(Scenario.Fault, s.Get("AMR-004"));
        Assert.True(ScenarioState.TryParse("warning", out _));
        Assert.False(ScenarioState.TryParse("explode", out _));
        Assert.False(ScenarioState.TryParse("42", out _));
    }
}

public class DashboardAggregatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("RAW", TaskBucket.Pending)] [InlineData("ACTIVE", TaskBucket.Pending)] [InlineData("DISPATCHABLE", TaskBucket.Pending)]
    [InlineData("BEING_PROCESSED", TaskBucket.Active)] [InlineData("FINISHED", TaskBucket.Completed)]
    [InlineData("FAILED", TaskBucket.Failed)] [InlineData("UNROUTABLE", TaskBucket.Failed)]
    [InlineData("WITHDRAWN", TaskBucket.Other)] [InlineData("mystery", TaskBucket.Other)] [InlineData(null, TaskBucket.Other)]
    public void Classify_MapsOpenTcsStates(string? state, TaskBucket expected) => Assert.Equal(expected, DashboardAggregator.Classify(state));

    [Fact]
    public void Count_SumsBuckets()
    {
        var src = "t";
        var c = DashboardAggregator.Count([new("1", null, "RAW", src), new("2", "A", "BEING_PROCESSED", src), new("3", "B", "BEING_PROCESSED", src),
            new("4", "A", "FINISHED", src), new("5", null, "FAILED", src), new("6", null, "WITHDRAWN", src)]);
        Assert.Equal(new TaskCounts(1, 2, 1, 1, 1), c);
    }

    [Fact]
    public void IsStale_TrueWhenMissingOrOlderThanThreshold()
    {
        Assert.True(DashboardAggregator.IsStale(null, Now));
        Assert.False(DashboardAggregator.IsStale(Now.UtcDateTime.AddSeconds(-14), Now));
        Assert.True(DashboardAggregator.IsStale(Now.UtcDateTime.AddSeconds(-16), Now));
    }

    [Fact]
    public void CountActive_ExcludesOfflineAndStale()
    {
        var fresh = Now.UtcDateTime.AddSeconds(-3);
        var n = DashboardAggregator.CountActive([("Normal", fresh), ("Fault", fresh), ("Offline", fresh),
            ("Normal", Now.UtcDateTime.AddMinutes(-5)), ("Normal", null)], Now);
        Assert.Equal(2, n);
    }
}

public class DataSourceClassifierTests
{
    [Theory]
    [InlineData("opentcs", "opentcs", true)] [InlineData("OpenTCS", "opentcs", true)]
    [InlineData("synthetic-telemetry", "synthetic", false)] [InlineData("demo-adapter", "demo", false)]
    [InlineData("whatever", "unknown", false)] [InlineData(null, "unknown", false)]
    public void Classify_NeverMarksNonOpenTcsAsLive(string? source, string kind, bool live)
    {
        var info = DataSourceClassifier.Classify(source);
        Assert.Equal(kind, info.Kind);
        Assert.Equal(live, info.IsLive);
    }
}
