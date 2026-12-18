// =====================================================================================
// Program.cs - the entry point of QuotesApi.
//
// This file runs once when the app starts. It does three jobs, in this order:
//   1. Reads configuration (appsettings, user-secrets, env vars, optionally Key Vault).
//   2. Registers services: logging, tracing, health checks, error handling, database,
//      authentication/authorization (most of that lives in ServiceExtensions.cs).
//   3. Builds the request pipeline (middleware order matters!) and maps the endpoints.
// =====================================================================================
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Observability;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

// CreateBuilder loads configuration in this order (a later source overrides an earlier one):
// appsettings.json -> appsettings.{Environment}.json -> user-secrets (Development only)
// -> environment variables -> command-line arguments.
var builder = WebApplication.CreateBuilder(args);

// ---- Optional: Azure Key Vault as an extra configuration source --------------------
// Problem it solves: secrets (signing key, connection strings) must never sit in a
// committed file. Key Vault stores them in Azure instead.
//
// It is opt-in: Key Vault is loaded only when the setting KeyVault:Uri has a value.
// Nothing sets it by default, so:
//   - Local runs use user-secrets (for example the Docker SQL Server connection string).
//   - Production does NOT need this either: Azure Container Apps reads the secrets from
//     Key Vault itself and passes them in as environment variables (infra/resources.bicep).
//   - Tests blank KeyVault:Uri on purpose so they can never call Azure.
// To try the real vault locally: KeyVault__Uri=https://<vault>.vault.azure.net/ dotnet run
//
// When loaded, it is added LAST, so a vault secret overrides the same key from any
// earlier source. Secret names use "--" where configuration uses ":"
// (vault secret "Jwt--SigningKey" becomes configuration key "Jwt:SigningKey").
// DefaultAzureCredential signs in with your `az login` identity locally, or with the
// app's managed identity in Azure. That identity needs the "Key Vault Secrets User" role.
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

// ---- Logging with Serilog ---------------------------------------------------------
// Serilog replaces the built-in logger and writes structured logs to the console, e.g.
//   [10:15:02 INF] 4bf92f35... QuotesApi.Repositories.QuoteRepository: Created quote 7 ...
// The TraceId in every line lets you find all log lines of one request.
//
// ClearProviders() removes the default console/debug loggers, otherwise every line would
// be printed twice (once by them and once by Serilog).
//
// The settings below matter mostly for tests, where several app instances run at once:
//   preserveStaticLogger: true -> each app instance gets its OWN logger instead of
//     replacing the global Log.Logger, so parallel test hosts don't steal each other's logs
//     (and don't fail with "logger already frozen").
//   writeToProviders: true -> Serilog also forwards each event to any other registered
//     logger provider (OpenTelemetry/Azure Monitor below, or a test's log collector).
builder.Logging.ClearProviders();
builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)   // log levels from the "Serilog" section
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()                     // picks up TraceId pushed by the middleware
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}"),
    preserveStaticLogger: true,
    writeToProviders: true);

// ---- Distributed tracing with OpenTelemetry ----------------------------------------
// A "trace" is the full story of one request: the HTTP request itself, each SQL query
// it ran, each outgoing HTTP call, and our own custom steps (spans). Viewing it in a
// tool like Jaeger or App Insights shows where the time went and what failed.
//
// - AddSource(Telemetry.ServiceName): listen to our own custom spans (for example
//   "rotate-refresh-token"). The name MUST match Telemetry.Source, otherwise those spans
//   are silently dropped.
// - AddAspNetCoreInstrumentation: one span per incoming HTTP request. Its trace id is the
//   same id TraceIdLoggingMiddleware writes into the logs, so logs and traces link up.
// - AddEntityFrameworkCoreInstrumentation: one span per SQL command.
// - AddHttpClientInstrumentation: one span per outgoing HTTP call (e.g. to Entra).
// - AddOtlpExporter: sends spans to an OTLP collector. The address comes from the env var
//   OTEL_EXPORTER_OTLP_ENDPOINT (default http://localhost:4317). Tests and production set
//   OpenTelemetry:OtlpExporter:Enabled=false, so they never wait on a collector that
//   doesn't exist.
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
    // Logs also flow through OpenTelemetry (Serilog forwards them, see writeToProviders).
    // LogTraceFlagsProcessor fixes a bug where Azure Monitor dropped every log written
    // during a request. It must be added here, BEFORE UseAzureMonitor() adds its exporter,
    // so it runs first. See Observability/LogTraceFlagsProcessor.cs for the full story.
    .WithLogging(l => l.AddProcessor(new LogTraceFlagsProcessor()));

// ---- Azure Monitor (Application Insights) ------------------------------------------
// Turned on only when AzureMonitor:ConnectionString has a value. In production Container
// Apps sets it as an environment variable; locally and in tests it is empty, so nothing is
// sent to Azure. UseAzureMonitor exports traces, metrics and logs. Structured log values
// such as QuoteId or UserId show up in App Insights as customDimensions you can query.
if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureMonitor:ConnectionString"]))
    otel.UseAzureMonitor();

// Health check for the hosting platform: GET /health returns 200 "Healthy" while the app
// is running. Container Apps calls it to decide whether to restart the container.
builder.Services.AddHealthChecks();

// Error responses use the standard "Problem Details" JSON format (RFC 7807), e.g.
// { "status": 400, "title": "...", "detail": "..." }, so clients get one consistent shape.
builder.Services.AddProblemDetails();

// Turns any unhandled exception into a clean Problem Details response instead of a crash
// page or stack trace. See Extensions/GlobalExceptionHandler.cs.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Our own services: database, repositories, JWT, authentication, authorization policies.
// See Extensions/ServiceExtensions.cs.
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// =====================================================================================
// Request pipeline (middleware). Every request passes through these IN ORDER, top to
// bottom, and the response travels back up. Changing the order changes the behaviour.
// =====================================================================================

// 1. Outermost: store the request's TraceId in the log context so EVERY log line written
//    while handling this request (including the summary line below) carries it.
app.UseMiddleware<TraceIdLoggingMiddleware>();

// 2. Writes one summary line per request, e.g. "HTTP GET /api/quotes responded 200 in 12 ms".
//    It is pointed at this app's own Serilog logger explicitly, because by default it would
//    use the global Log.Logger, which we deliberately never set (see preserveStaticLogger).
app.UseSerilogRequestLogging(o => o.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

// 3. Catches exceptions thrown by anything further down and hands them to
//    GlobalExceptionHandler, which returns a 400 or 500 Problem Details response.
app.UseExceptionHandler();

// 4. Client disconnected? When a user closes the browser or cancels a slow request,
//    ASP.NET Core cancels RequestAborted and our code throws OperationCanceledException.
//    That is not a server bug, so we don't want it logged as a 500 error.
//    Here we catch it, log a warning instead, and set status 499 ("client closed request",
//    a convention from Nginx - not an official HTTP code). The client never sees it because
//    it is gone, but it shows up in the logs so slow endpoints can be spotted.
//    The "when" filter only catches cancellations caused by the client. Any other
//    OperationCanceledException (e.g. a database timeout) still reaches the exception
//    handler above and becomes a 500.
//    This must sit AFTER UseExceptionHandler (so inside it); otherwise the exception
//    handler would catch the cancellation first and this code would never run.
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

// 5. Authentication: reads the "Authorization: Bearer <token>" header, validates the JWT
//    and fills HttpContext.User. Answers "who are you?".
app.UseAuthentication();
// 6. Authorization: checks the endpoint's policy (e.g. "can-edit-quotes") against that user.
//    Answers "are you allowed to do this?". Must come after authentication.
app.UseAuthorization();

// Before accepting traffic: create/upgrade the database schema and seed the test users.
// See ApplyDatabaseMigrationsAsync in Extensions/ServiceExtensions.cs.
await app.Services.ApplyDatabaseMigrationsAsync();

// ---- Endpoints ----------------------------------------------------------------------
// /health has no authorization on purpose: the platform's health probe sends no token.
app.MapHealthChecks("/health");

app.MapAuthEndpoints();        // /api/auth/login, /refresh, /logout
app.MapQuoteEndpoints();       // /api/quotes
app.MapCollectionEndpoints();  // /api/collections

if (app.Environment.IsDevelopment())
    app.MapPerfEndpoints();


// Starts the web server and blocks until the app shuts down.
app.Run();

// Top-level statements create a hidden "Program" class. Declaring it public and partial
// lets the test projects refer to it, as in WebApplicationFactory<Program>, to start the
// whole app in memory.
public partial class Program { }
