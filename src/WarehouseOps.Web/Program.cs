using Microsoft.EntityFrameworkCore;
using WarehouseOps.Web.Anomalies;
using WarehouseOps.Web.Copilot;
using WarehouseOps.Web.Dashboard;
using WarehouseOps.Web.Data;
using WarehouseOps.Web.Telemetry;
using WarehouseOps.Web.Incidents;
using WarehouseOps.Web.Infrastructure;
using WarehouseOps.Web.Transport;

var builder = WebApplication.CreateBuilder(args);

// Local single-operator demo: bind to loopback only unless overridden.
if (string.IsNullOrEmpty(builder.Configuration["ASPNETCORE_URLS"]) && string.IsNullOrEmpty(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://localhost:5080");

builder.Services.AddControllers();
builder.Services.AddRazorPages();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<TelemetryOptions>(builder.Configuration.GetSection(TelemetryOptions.Section));
builder.Services.AddSingleton<ScenarioState>();
builder.Services.AddScoped<TelemetryIngestService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddHostedService<TelemetryGeneratorService>();
builder.Services.Configure<AnomalyOptions>(builder.Configuration.GetSection(AnomalyOptions.Section));
builder.Services.AddSingleton<AnomalyStatusStore>();
builder.Services.Configure<IncidentOptions>(builder.Configuration.GetSection(IncidentOptions.Section));
builder.Services.AddScoped<IncidentService>();
builder.Services.Configure<CopilotOptions>(builder.Configuration.GetSection(CopilotOptions.Section));
builder.Services.AddScoped<EvidenceRetriever>();
builder.Services.AddScoped<CopilotService>();
builder.Services.AddHttpClient<CopilotClient>((sp, c) =>
{
    var a = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AnomalyOptions>>().Value;
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CopilotOptions>>().Value;
    c.BaseAddress = new Uri(a.ServiceUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
});
builder.Services.AddScoped<AnomalyEvaluationService>();
builder.Services.AddHttpClient<AnomalyClient>((sp, c) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AnomalyOptions>>().Value;
    c.BaseAddress = new Uri(o.ServiceUrl.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
});

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "Connection string 'Default' is not configured. Set ConnectionStrings__Default (see .env.example).");
builder.Services.AddDbContext<WarehouseOpsDbContext>(o => o.UseNpgsql(connectionString));

builder.Services.Configure<TransportOptions>(builder.Configuration.GetSection(TransportOptions.Section));
builder.Services.Configure<OpenTcsOptions>(builder.Configuration.GetSection(OpenTcsOptions.Section));
var useOpenTcs = string.Equals(builder.Configuration[$"{TransportOptions.Section}:Adapter"], "OpenTcs",
    StringComparison.OrdinalIgnoreCase);
if (useOpenTcs)
{
    builder.Services.AddHttpClient<ITransportSystemAdapter, OpenTcsAdapter>((sp, c) =>
    {
        var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpenTcsOptions>>().Value;
        c.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
        c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = true });
}
else
{
    builder.Services.AddSingleton<ITransportSystemAdapter, DemoTransportAdapter>();
}

var app = builder.Build();

app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseStaticFiles();
app.MapControllers();
app.MapRazorPages();

// Apply migrations and additive seed at startup. Nothing is ever deleted here.
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<WarehouseOpsDbContext>();
    try
    {
        await db.Database.MigrateAsync();
        await DbSeeder.SeedAsync(db, TimeProvider.System);
        await DbSeeder.SeedKnowledgeAsync(db, TimeProvider.System, Path.Combine(AppContext.BaseDirectory, "Knowledge"));
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database migration/seed failed. /api/health will report the database as unreachable.");
    }
}

app.Run();

public partial class Program;
