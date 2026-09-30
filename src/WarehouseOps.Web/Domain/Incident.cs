namespace WarehouseOps.Web.Domain;

public enum IncidentStatus { Open = 0, Acknowledged = 1, Investigating = 2, Resolved = 3, Closed = 4 }

public class Incident
{
    public long Id { get; set; }
    public int EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }

    /// <summary>The first persisted anomaly that opened this incident (null if it could not be determined).</summary>
    public long? AnomalyEventId { get; set; }
    public AnomalyEvent? AnomalyEvent { get; set; }

    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Severity { get; set; } = "WARNING";
    public IncidentStatus Status { get; set; } = IncidentStatus.Open;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public string? AcknowledgedBy { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
    public string? ResolutionNotes { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    /// <summary>How many detector runs re-observed this condition while the incident was active (deduplication counter).</summary>
    public int OccurrenceCount { get; set; } = 1;
    public DateTime LastOccurrenceAtUtc { get; set; }
}

/// <summary>Append-only audit record. A database trigger rejects UPDATE and DELETE.</summary>
public class IncidentActivity
{
    public long Id { get; set; }
    public long IncidentId { get; set; }
    public Incident? Incident { get; set; }
    public string ActionType { get; set; } = "";
    public string Actor { get; set; } = "";
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? Comment { get; set; }
    public DateTime TimestampUtc { get; set; }
}
