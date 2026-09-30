namespace WarehouseOps.Web.Domain;

/// <summary>A curated demonstration SOP text used for keyword retrieval (no vector database).</summary>
public class KnowledgeDocument
{
    public int Id { get; set; }
    public string Title { get; set; } = "";

    /// <summary>Stable slug, e.g. "sop-motor-overheating". Used as the evidence reference "sop:{Source}".</summary>
    public string Source { get; set; } = "";
    public string Content { get; set; } = "";
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>History of copilot questions and the (validated) structured answers that were returned.</summary>
public class CopilotSession
{
    public long Id { get; set; }
    public long? IncidentId { get; set; }
    public Incident? Incident { get; set; }
    public string Question { get; set; } = "";
    public string ResponseJson { get; set; } = "";
    public string EvidenceReferencesJson { get; set; } = "";
    public string Model { get; set; } = "";
    public int ElapsedMs { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
