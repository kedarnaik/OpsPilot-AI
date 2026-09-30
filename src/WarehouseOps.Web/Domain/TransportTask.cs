namespace WarehouseOps.Web.Domain;

public class TransportTask
{
    public int Id { get; set; }
    public string ExternalTransportOrderId { get; set; } = "";
    public int? AssignedEquipmentId { get; set; }
    public Equipment? AssignedEquipment { get; set; }

    /// <summary>Raw state as reported by the source system (openTCS transport order state or demo state).</summary>
    public string Status { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTime? StartTimeUtc { get; set; }
    public DateTime? CompletedTimeUtc { get; set; }
}
