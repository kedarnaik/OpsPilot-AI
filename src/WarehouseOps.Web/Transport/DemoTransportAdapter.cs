namespace WarehouseOps.Web.Transport;

/// <summary>Deterministic fake transport system. Everything it returns is labelled DEMO.</summary>
public class DemoTransportAdapter : ITransportSystemAdapter
{
    public const string SourceName = "demo-adapter";

    public AdapterMode Mode => AdapterMode.Demo;

    public IReadOnlyList<WarehouseLocation> Locations { get; } =
    [
        new("receiving", "Receiving"), new("storage-a", "Storage A"), new("storage-b", "Storage B"),
        new("picking", "Picking"), new("packing", "Packing"), new("dispatch", "Dispatch"),
        new("charging", "Charging")
    ];

    private static readonly VehicleSnapshot[] Vehicles =
    [
        new("AMR-001", "storage-a", "IDLE", SourceName),
        new("AMR-002", "picking", "EXECUTING", SourceName),
        new("AMR-003", "packing", "EXECUTING", SourceName),
        new("AMR-004", "storage-b", "EXECUTING", SourceName),
        new("AMR-005", "charging", "CHARGING", SourceName)
    ];

    private static readonly TransportOrderSnapshot[] Orders =
    [
        new("DEMO-TO-001", "AMR-002", "BEING_PROCESSED", SourceName),
        new("DEMO-TO-002", "AMR-003", "BEING_PROCESSED", SourceName),
        new("DEMO-TO-003", "AMR-004", "BEING_PROCESSED", SourceName),
        new("DEMO-TO-004", null, "DISPATCHABLE", SourceName),
        new("DEMO-TO-005", "AMR-001", "FINISHED", SourceName)
    ];

    public Task<AdapterStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(new AdapterStatus(
        AdapterMode.Demo, true, "DEMO MODE",
        "Simulated transport data from the built-in demo adapter. Not connected to openTCS.", null));

    public Task<IReadOnlyList<VehicleSnapshot>> GetVehiclesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VehicleSnapshot>>(Vehicles);

    public Task<IReadOnlyList<TransportOrderSnapshot>> GetTransportOrdersAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TransportOrderSnapshot>>(Orders);
}
