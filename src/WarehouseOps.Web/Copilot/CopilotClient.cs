using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WarehouseOps.Web.Copilot;

public class CopilotOptions
{
    public const string Section = "Copilot";
    /// <summary>Must exceed the Python service's Ollama timeout (280 s by default). Local CPU inference is slow on laptops.</summary>
    public int TimeoutSeconds { get; set; } = 300;
}

// Wire contract of the Python copilot endpoint (camelCase JSON).
public record CopilotWireRequest(string Question, string? EquipmentId, long? IncidentId, IReadOnlyList<EvidenceItem> Evidence);

public record CopilotAnswer(string Summary, List<string> Observations, List<string> PossibleCauses,
    List<string> RecommendedInvestigations, List<string> EvidenceReferences, List<string> Limitations, string Model);

public record CopilotStatus(bool ServiceReachable, bool OllamaReachable, bool ModelAvailable, string? Model);

public enum CopilotCallResult { Ok, Unavailable, Timeout, Busy, BadOutput }

public record CopilotCall(CopilotCallResult Result, CopilotAnswer? Answer, string? Error);

/// <summary>Calls the Python copilot service. One attempt, no retry loops; every failure is mapped to a result, never thrown.</summary>
public class CopilotClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CopilotCall> AskAsync(CopilotWireRequest request, CancellationToken ct)
    {
        try
        {
            using var res = await http.PostAsJsonAsync("copilot/ask", request, Json, ct);
            if (res.StatusCode == HttpStatusCode.ServiceUnavailable) return new(CopilotCallResult.Unavailable, null, await Detail(res));
            if (res.StatusCode == HttpStatusCode.GatewayTimeout) return new(CopilotCallResult.Timeout, null, await Detail(res));
            if ((int)res.StatusCode == 429) return new(CopilotCallResult.Busy, null, await Detail(res));
            if (res.StatusCode == HttpStatusCode.BadGateway) return new(CopilotCallResult.BadOutput, null, await Detail(res));
            res.EnsureSuccessStatusCode();
            var answer = await res.Content.ReadFromJsonAsync<CopilotAnswer>(Json, ct);
            return answer is null ? new(CopilotCallResult.BadOutput, null, "Empty response from AI service.") : new(CopilotCallResult.Ok, answer, null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Our own HttpClient timeout elapsed: the service is reachable but did not answer in time.
            return new(CopilotCallResult.Timeout, null, "The AI service did not answer in time. The local model is probably too slow or short of memory right now.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return new(CopilotCallResult.Unavailable, null, ex.Message);
        }
    }

    public async Task<CopilotStatus> StatusAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync("copilot/status", cts.Token));
            var r = doc.RootElement;
            return new(true, r.GetProperty("ollamaReachable").GetBoolean(), r.GetProperty("modelAvailable").GetBoolean(),
                r.TryGetProperty("model", out var m) ? m.GetString() : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return new(false, false, false, null);
        }
    }

    private static async Task<string?> Detail(HttpResponseMessage res)
    {
        try { using var d = JsonDocument.Parse(await res.Content.ReadAsStringAsync()); return d.RootElement.TryGetProperty("detail", out var x) ? x.ToString() : null; }
        catch (JsonException) { return null; }
    }
}
