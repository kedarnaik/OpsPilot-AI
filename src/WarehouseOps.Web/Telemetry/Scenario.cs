using System.Collections.Concurrent;

namespace WarehouseOps.Web.Telemetry;

public enum Scenario { Normal, Warning, Fault }

/// <summary>Per-equipment simulation scenario. In-memory only; resets to NORMAL on restart.</summary>
public class ScenarioState
{
    private readonly ConcurrentDictionary<string, Scenario> _byEquipment = new();

    public Scenario Get(string equipmentId) => _byEquipment.TryGetValue(equipmentId, out var s) ? s : Scenario.Normal;
    public void Set(string equipmentId, Scenario s) => _byEquipment[equipmentId] = s;
    public IReadOnlyDictionary<string, Scenario> Snapshot() => new Dictionary<string, Scenario>(_byEquipment);

    public static bool TryParse(string? name, out Scenario s) =>
        Enum.TryParse(name, ignoreCase: true, out s) && Enum.IsDefined(s);
}
