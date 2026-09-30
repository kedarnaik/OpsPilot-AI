using System.Net.Http.Json;
using System.Text.Json;

namespace WarehouseOps.Web.Anomalies;

/// <summary>Typed HTTP client for the Python anomaly service. Single attempt per call; no retry loops.</summary>
public class AnomalyClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<EvalResponse> EvaluateAsync(EvalRequest request, CancellationToken ct)
    {
        using var res = await http.PostAsJsonAsync("anomalies/evaluate", request, Json, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<EvalResponse>(Json, ct)
               ?? throw new JsonException("Empty response from anomaly service.");
    }

    /// <summary>Returns the detector version if the service answers /health, otherwise null.</summary>
    public async Task<string?> PingAsync(CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync("health", ct));
            return doc.RootElement.TryGetProperty("detectorVersion", out var v) ? v.GetString() : "unknown";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }
}
