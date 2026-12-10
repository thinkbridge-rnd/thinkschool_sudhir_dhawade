using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Observability;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(Telemetry.ServiceName))
    .WithTracing(t =>
    {
        t.AddSource(Telemetry.ServiceName)
            .AddAspNetCoreInstrumentation()
            .AddEntityFrameworkCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (builder.Configuration.GetValue("OpenTelemetry:OtlpExporter:Enabled", true))
            t.AddOtlpExporter();
    });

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

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

// Makes the implicit Program class visible to WebApplicationFactory in Tests.Domain.
public partial class Program { }