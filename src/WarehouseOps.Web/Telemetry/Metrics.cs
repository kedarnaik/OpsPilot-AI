namespace WarehouseOps.Web.Telemetry;

public static class Metrics
{
    public const string MotorTemperatureC = "motorTemperatureC";
    public const string BatteryPercent = "batteryPercent";
    public const string VibrationIndex = "vibrationIndex";
    public const string TaskDurationSeconds = "taskDurationSeconds";
    public const string StopRetryCount = "stopRetryCount";

    public static readonly IReadOnlyDictionary<string, string> Units = new Dictionary<string, string>
    {
        [MotorTemperatureC] = "C",
        [BatteryPercent] = "%",
        [VibrationIndex] = "index (synthetic units)",
        [TaskDurationSeconds] = "s",
        [StopRetryCount] = "count"
    };

    public static bool IsKnown(string name) => Units.ContainsKey(name);
}
