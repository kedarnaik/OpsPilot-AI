using System.Diagnostics;
using System.Text.Json;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Domain;

namespace WarehouseOps.Web.Copilot;

public enum CopilotOutcome { Ok, Invalid, NotFound, Unavailable, TimedOut, Busy, BadOutput }

public record CopilotResult(CopilotOutcome Outcome, string? Error, CopilotAnswerDto? Answer);

/// <param name="GeneratedBy">"model" when the LLM answered; "system" for the deterministic insufficient-evidence reply (no model call).</param>
public record CopilotAnswerDto(long? SessionId, string Summary, List<string> Observations, List<string> PossibleCauses,
    List<string> RecommendedInvestigations, List<string> EvidenceReferences, List<string> Limitations,
    string GeneratedBy, string Model, int ElapsedMs, IReadOnlyList<EvidenceItem> RetrievedEvidence, string? EquipmentId, long? IncidentId);

/// <summary>
/// Read-only investigation helper. Retrieves bounded evidence, asks the local model to summarise it, then re-validates
/// every evidence reference against what was actually retrieved. It never changes incidents, equipment or configuration;
/// the only thing it writes is its own question/answer history.
/// </summary>
public class CopilotService(EvidenceRetriever retriever, CopilotClient client, WarehouseOpsDbContext db, TimeProvider clock, ILogger<CopilotService> log)
{
    public const int MaxQuestionLength = 500;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CopilotResult> AskAsync(string? question, long? incidentId, string? equipmentId, CancellationToken ct)
    {
        var q = question?.Trim();
        if (string.IsNullOrEmpty(q)) return new(CopilotOutcome.Invalid, "question is required.", null);
        if (q.Length > MaxQuestionLength) return new(CopilotOutcome.Invalid, $"question must be at most {MaxQuestionLength} characters.", null);
        if (equipmentId is { Length: > 64 }) return new(CopilotOutcome.Invalid, "equipmentId is too long.", null);

        var sw = Stopwatch.StartNew();
        var bundle = await retriever.RetrieveAsync(q, incidentId, equipmentId?.Trim().ToUpperInvariant(), ct);
        if (bundle.ScopeError is not null)
            return new(bundle.ScopeError.StartsWith("Incident", StringComparison.Ordinal) ? CopilotOutcome.NotFound : CopilotOutcome.Invalid, bundle.ScopeError, null);

        var allowed = bundle.Ids;

        // Not enough stored evidence: say so explicitly instead of asking a model to guess.
        if (!bundle.HasOperationalEvidence)
        {
            var dto = new CopilotAnswerDto(null,
                "There is not enough stored evidence to answer this question.",
                [], [], ["Check that telemetry is being generated and that the anomaly service is running, then ask again."], [],
                ["No telemetry, anomaly or incident records were found for this scope, so no analysis was attempted. This reply was produced by rules, not by the AI model."],
                "system", "none", (int)sw.ElapsedMilliseconds, bundle.Items, bundle.EquipmentRef, bundle.IncidentId);
            return new(CopilotOutcome.Ok, null, dto);
        }

        var call = await client.AskAsync(new CopilotWireRequest(q, bundle.EquipmentRef, bundle.IncidentId, bundle.Items), ct);
        if (call.Result == CopilotCallResult.Unavailable)
        {
            log.LogWarning("AI service unavailable: {Error}", call.Error);
            return new(CopilotOutcome.Unavailable, call.Error ?? "The AI service is not reachable.", null);
        }
        if (call.Result == CopilotCallResult.Timeout)
        {
            log.LogWarning("AI answer timed out: {Error}", call.Error);
            return new(CopilotOutcome.TimedOut, call.Error ?? "The local model did not finish in time.", null);
        }
        if (call.Result == CopilotCallResult.Busy)
            return new(CopilotOutcome.Busy, call.Error ?? "Another question is still being answered.", null);
        if (call.Result == CopilotCallResult.BadOutput)
            return new(CopilotOutcome.BadOutput, call.Error ?? "The AI service returned an unusable answer.", null);

        var a = call.Answer!;
        var (valid, dropped) = CopilotLogic.FilterReferences(a.EvidenceReferences, allowed);
        var limitations = a.Limitations.ToList();
        if (dropped.Count > 0)
            limitations.Add($"{dropped.Count} evidence reference(s) proposed by the model did not match any retrieved record and were removed.");
        if (valid.Count == 0)
            limitations.Add("The model did not cite any retrieved record; treat this answer with extra caution.");

        sw.Stop();
        var response = new CopilotAnswerDto(null, a.Summary, a.Observations, a.PossibleCauses, a.RecommendedInvestigations, valid.ToList(),
            limitations, "model", a.Model, (int)sw.ElapsedMilliseconds, bundle.Items, bundle.EquipmentRef, bundle.IncidentId);

        var session = new CopilotSession
        {
            IncidentId = bundle.IncidentId, Question = q, Model = a.Model, ElapsedMs = response.ElapsedMs,
            ResponseJson = JsonSerializer.Serialize(response with { RetrievedEvidence = [] }, Json),
            EvidenceReferencesJson = JsonSerializer.Serialize(valid, Json),
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        };
        db.CopilotSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new(CopilotOutcome.Ok, null, response with { SessionId = session.Id });
    }
}
