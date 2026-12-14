using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Observability;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Key Vault is loaded only when KeyVault:Uri is set (appsettings.Development.json;
// the test factories blank it so tests/CI never call Azure). Must run BEFORE anything
// reads secrets: "AzureMonitor--ConnectionString" in the vault becomes
// AzureMonitor:ConnectionString here ("--" -> ":"). Locally, DefaultAzureCredential
// uses your `az login` identity (needs the "Key Vault Secrets User" role).
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

// Serilog replaces the default logger. Configured per-host (no static Log.Logger /
// bootstrap logger) so multiple WebApplicationFactory instances in tests don't hit
// "logger already frozen".
// preserveStaticLogger: true  -> each host uses its OWN logger instance instead of
//   overwriting the global Log.Logger (otherwise parallel test hosts steal each
//   other's log events).
// writeToProviders: true      -> any ILoggerProvider registered elsewhere (e.g. test
//   log capture) still receives events.
// Drop the default console/debug providers so writeToProviders doesn't print every
// line twice. Providers added later (e.g. by tests) are still forwarded to.
builder.Logging.ClearProviders();
builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}"),
    preserveStaticLogger: true,
    writeToProviders: true);

// Tracing. AddSource must use the SAME name as Telemetry.Source, or custom spans
// (e.g. rotate-refresh-token) are dropped. ASP.NET Core instrumentation creates the
// request Activity, so TraceIdLoggingMiddleware's TraceId == the exported trace id.
// OTLP endpoint comes from OTEL_EXPORTER_OTLP_ENDPOINT (default http://localhost:4317).
// OpenTelemetry:OtlpExporter:Enabled=false (set by the test factories) skips the
// exporter, so tests never need a collector or wait on export retries at shutdown.
var otel = builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(Telemetry.ServiceName))
    .WithTracing(t =>
    {
        t.AddSource(Telemetry.ServiceName)
            .AddAspNetCoreInstrumentation()
            .AddEntityFrameworkCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (builder.Configuration.GetValue("OpenTelemetry:OtlpExporter:Enabled", true))
            t.AddOtlpExporter();
    })
    // OpenTelemetry log pipeline. Serilog (writeToProviders: true) forwards every event to
    // its ILoggerProvider. LogTraceFlagsProcessor is registered here, before
    // UseAzureMonitor() adds its exporter, so it runs first: without it Azure Monitor
    // drops every log written inside a request (see the processor for why).
    .WithLogging(l => l.AddProcessor(new LogTraceFlagsProcessor()));

// Azure Monitor (App Insights) only when a connection string is configured — it comes
// from Key Vault, never from a committed file. UseAzureMonitor reads
// AzureMonitor:ConnectionString itself and exports traces (including the custom
// rotate-refresh-token span), metrics and logs. It runs alongside the OTLP exporter above.
// Its OpenTelemetry ILoggerProvider is registered after ClearProviders(), so Serilog's
// writeToProviders: true forwards every event to it; structured properties such as
// QuoteId/UserId land in App Insights as customDimensions.
if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureMonitor:ConnectionString"]))
    otel.UseAzureMonitor();

// Liveness probe for container orchestrators: GET /health -> 200 "Healthy".
builder.Services.AddHealthChecks();

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Outermost: push TraceId into LogContext for everything below, including the
// Serilog request-summary line written by UseSerilogRequestLogging.
app.UseMiddleware<TraceIdLoggingMiddleware>();
// One summary line per request. Point it at this host's logger explicitly — by
// default it falls back to the static Log.Logger, which we deliberately don't set.
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

app.UseExceptionHandler();

// Catch OperationCanceledException when the client disconnects and return 499.
// 499 is not an official HTTP status — it is an Nginx convention meaning
// "client closed the request". The cancelled client never sees it, but it
// appears in server logs so you can monitor long-tail requests.
// Must be registered AFTER UseExceptionHandler (i.e. inside it): otherwise the
// exception handler swallows the aborted request first and this never runs.
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogWarning(
            "Client disconnected: {Method} {Path}", ctx.Request.Method, ctx.Request.Path);

        if (!ctx.Response.HasStarted)
            ctx.Response.StatusCode = 499;
    }
});

app.UseAuthentication();  // who are you?
app.UseAuthorization();   // are you allowed?

await app.Services.ApplyDatabaseMigrationsAsync();

// Anonymous on purpose: probes carry no token. Mapped first, before the API endpoints.
app.MapHealthChecks("/health");

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

// Makes the implicit Program class visible to WebApplicationFactory in Tests.Domain.
public partial class Program { }