namespace WarehouseOps.Web.Transport;

public enum AdapterMode { Demo, OpenTcs }

public record WarehouseLocation(string Id, string Name);

/// <param name="Position">Last known position name as reported by the source (null if unknown).</param>
/// <param name="State">Raw vehicle state string from the source.</param>
public record VehicleSnapshot(string VehicleId, string? Position, string State, string Source);

/// <param name="State">Raw transport order state from the source (openTCS: RAW, ACTIVE, DISPATCHABLE, BEING_PROCESSED, FINISHED, FAILED...).</param>
public record TransportOrderSnapshot(string OrderId, string? Vehicle, string State, string Source);

public record AdapterStatus(AdapterMode Mode, bool Reachable, string Label, string? Detail, string? SourceVersion);

/// <summary>Read-only view of the transport system. No commands are ever sent through this interface.</summary>
public interface ITransportSystemAdapter
{
    AdapterMode Mode { get; }
    IReadOnlyList<WarehouseLocation> Locations { get; }
    Task<AdapterStatus> GetStatusAsync(CancellationToken ct);
    Task<IReadOnlyList<VehicleSnapshot>> GetVehiclesAsync(CancellationToken ct);
    Task<IReadOnlyList<TransportOrderSnapshot>> GetTransportOrdersAsync(CancellationToken ct);
}
