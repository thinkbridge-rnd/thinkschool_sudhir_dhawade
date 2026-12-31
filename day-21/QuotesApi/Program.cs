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

// Opt-in: loaded only when KeyVault:Uri is set (production gets secrets as env vars from
// Container Apps instead). Added last, so a vault secret overrides every earlier source.
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

// ClearProviders: otherwise every line is printed twice.
// preserveStaticLogger: each host gets its own logger, so parallel test hosts don't collide
// ("logger already frozen"). writeToProviders: also feeds OpenTelemetry / Azure Monitor.
builder.Logging.ClearProviders();
builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)   // log levels from the "Serilog" section
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()                     // picks up TraceId pushed by the middleware
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}"),
    preserveStaticLogger: true,
    writeToProviders: true);

// AddSource must use the same name as Telemetry.Source, or custom spans are silently dropped.
// Tests and production set OpenTelemetry:OtlpExporter:Enabled=false (no collector there).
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
    // Must be added before UseAzureMonitor() so it runs first. See LogTraceFlagsProcessor.cs.
    .WithLogging(l => l.AddProcessor(new LogTraceFlagsProcessor()));

if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureMonitor:ConnectionString"]))
    otel.UseAzureMonitor();

builder.Services.AddHealthChecks();

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddInfrastructure(builder.Configuration);

// Add MediatR for handling commands and queries. cfg registers all handlers from the current assembly.
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));

var app = builder.Build();

// Outermost, so every log line of the request (including the summary below) gets the TraceId.
app.UseMiddleware<TraceIdLoggingMiddleware>();

// Explicit logger: the default is the static Log.Logger, which is never set (preserveStaticLogger).
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

app.UseExceptionHandler();

// Client disconnects become a warning + 499 instead of a logged 500. The `when` filter lets
// other cancellations (e.g. a database timeout) reach the exception handler as a 500.
// Must sit inside UseExceptionHandler, or the handler would catch the cancellation first.
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogWarning(
            "Client disconnected: {Method} {Path}", ctx.Request.Method, ctx.Request.Path);

        // If part of the response was already sent, the status code can't be changed anymore.
        if (!ctx.Response.HasStarted)
            ctx.Response.StatusCode = 499;
    }
});

app.UseAuthentication();
app.UseAuthorization();

await app.Services.ApplyDatabaseMigrationsAsync();

// /health is anonymous on purpose: the platform's probe sends no token.
app.MapHealthChecks("/health");

app.MapAuthEndpoints();        // /api/auth/login, /refresh, /logout
app.MapQuoteEndpoints();       // /api/quotes
app.MapCollectionEndpoints();  // /api/collections

if (app.Environment.IsDevelopment())
    app.MapPerfEndpoints();


app.Run();

// Lets the test projects use WebApplicationFactory<Program>.
public partial class Program { }
