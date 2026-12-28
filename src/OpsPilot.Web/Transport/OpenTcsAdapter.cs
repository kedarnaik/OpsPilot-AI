using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace OpsPilot.Web.Transport;

public class TransportOptions
{
    public const string Section = "Transport";

    /// <summary>"Demo" or "OpenTcs".</summary>
    public string Adapter { get; set; } = "Demo";
}

public class OpenTcsOptions
{
    public const string Section = "OpenTcs";

    /// <summary>Base URL of the openTCS web API v8, e.g. http://localhost:55300/v8 (spec default port 55300).</summary>
    public string BaseUrl { get; set; } = "http://localhost:55300/v8";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public int TimeoutSeconds { get; set; } = 5;
}

/// <summary>
/// Read-only adapter for the openTCS web API v8. Uses only endpoints and fields from the v8 OpenAPI spec:
/// POST /login, GET /kernel/version, GET /vehicles (name, state.state, currentPosition), GET /transportOrders
/// (name, state, processingVehicle). Sends no commands.
/// </summary>
public sealed class OpenTcsAdapter : ITransportSystemAdapter, IDisposable
{
    public const string SourceName = "opentcs";

    private readonly HttpClient _http;
    private readonly OpenTcsOptions _opt;
    private readonly ILogger<OpenTcsAdapter> _log;
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private bool _loggedIn;

    public OpenTcsAdapter(HttpClient http, IOptions<OpenTcsOptions> opt, ILogger<OpenTcsAdapter> log)
    {
        _http = http;
        _opt = opt.Value;
        _log = log;
    }

    public void Dispose() => _loginLock.Dispose();

    public AdapterMode Mode => AdapterMode.OpenTcs;

    // openTCS plant model locations are model-specific; none are assumed here.
    public IReadOnlyList<WarehouseLocation> Locations { get; } = [];

    public async Task<AdapterStatus> GetStatusAsync(CancellationToken ct)
    {
        try
        {
            using var doc = await GetJsonAsync("kernel/version", ct);
            var version = doc.RootElement.TryGetProperty("baselineVersion", out var v) ? v.GetString() : null;
            return new AdapterStatus(AdapterMode.OpenTcs, true, "OPENTCS LIVE", $"Connected to {_opt.BaseUrl}", version);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            _log.LogWarning(ex, "openTCS unreachable at {Url}", _opt.BaseUrl);
            return new AdapterStatus(AdapterMode.OpenTcs, false, "OPENTCS NOT CONNECTED", ex.Message, null);
        }
    }

    public async Task<IReadOnlyList<VehicleSnapshot>> GetVehiclesAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("vehicles", ct);
        return doc.RootElement.EnumerateArray().Select(e => new VehicleSnapshot(
            Str(e, "name") ?? "?", NameOf(e, "currentPosition"), NameOf(e, "state") ?? "UNKNOWN", SourceName)).ToList();
    }

    public async Task<IReadOnlyList<TransportOrderSnapshot>> GetTransportOrdersAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("transportOrders", ct);
        return doc.RootElement.EnumerateArray().Select(e => new TransportOrderSnapshot(
            Str(e, "name") ?? "?", NameOf(e, "processingVehicle"), Str(e, "state") ?? "UNKNOWN", SourceName)).ToList();
    }

    private static string? Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    // Reference fields may be a plain string or an object carrying a name; tolerate both.
    private static string? NameOf(JsonElement e, string prop)
    {
        if (!e.TryGetProperty(prop, out var p)) return null;
        return p.ValueKind switch
        {
            JsonValueKind.String => p.GetString(),
            // Vehicle "state" is an object {state, timestamp} in web API v8; other references carry a name.
            JsonValueKind.Object => Str(p, "name") ?? Str(p, "state"),
            _ => null
        };
    }

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        await EnsureLoggedInAsync(ct);
        var resp = await _http.GetAsync(path, ct);
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            _loggedIn = false;
            await EnsureLoggedInAsync(ct);
            resp = await _http.GetAsync(path, ct);
        }
        resp.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    private async Task EnsureLoggedInAsync(CancellationToken ct)
    {
        if (_loggedIn || string.IsNullOrEmpty(_opt.Username)) return;
        await _loginLock.WaitAsync(ct);
        try
        {
            if (_loggedIn) return;
            var body = JsonSerializer.Serialize(new { username = _opt.Username, password = _opt.Password ?? "" });
            using var resp = await _http.PostAsync("login", new StringContent(body, Encoding.UTF8, "application/json"), ct);
            resp.EnsureSuccessStatusCode();
            _loggedIn = true; // JSESSIONID cookie is kept by the HttpClient's cookie container
        }
        finally { _loginLock.Release(); }
    }
}
