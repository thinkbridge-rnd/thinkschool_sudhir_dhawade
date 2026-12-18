using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Regression test for a real production bug: "the App Insights traces table only gets
// Microsoft.Hosting.Lifetime logs". The app's own logs (e.g. "Created quote") never
// arrived in Azure, so nobody could debug requests in production.
//
// Path under test: ILogger -> Serilog (writeToProviders: true) -> OpenTelemetry logger
// provider -> exporters. An in-memory exporter stands in for Azure Monitor and sits at the
// same place in the log pipeline, so it sees each record exactly as the Azure exporter would.
//
// Root cause: the Azure Monitor exporter's trace-based log sampler only ships a log that has
// a trace context when its TraceFlags are exactly Recorded. On .NET 10, request Activities
// also carry the W3C level-2 RandomTraceId flag (Recorded | RandomTraceId == 3), so every log
// written during a request was silently dropped while the request span itself was still
// exported. Logs without a trace (Hosting.Lifetime) were unaffected.
// The fix is Observability/LogTraceFlagsProcessor.cs, which resets the flags to Recorded.
public class AzureMonitorLogExportTests
{
    // POST a quote and check the "Created quote" log reaches the export point with:
    // the QuoteId and UserId values, the trace id of that same request, and TraceFlags
    // exactly Recorded (so Azure Monitor would keep it, not drop it).
    [Fact]
    public async Task PostQuote_ExportsQuoteRepositoryLog_WithQuoteIdUserIdAndRequestTrace_AsSampledForAzureMonitor()
    {
        // Arrange: in-memory "exporters" are just lists that collect every exported log
        // record and span, so the test can inspect them.
        var logs = new LockedCollection<LogRecord>();
        var spans = new LockedCollection<Activity>();
        using var baseFactory = new IntegrationFactory();
        await using var factory = baseFactory.WithWebHostBuilder(b => b
            .ConfigureTestServices(s =>
            {
                // Registered the same way UseAzureMonitor() registers its log exporter:
                // into the app's OpenTelemetry logging pipeline, after Program.cs's setup.
                s.AddOpenTelemetry().WithLogging(l => l.AddInMemoryExporter(logs));
                s.ConfigureOpenTelemetryTracerProvider(t => t.AddInMemoryExporter(spans));
            }));
        var client = factory.CreateClient();
        // Mint from the SAME host the request goes to (don't start baseFactory's host).
        // User 42 is used so the UserId check below is easy to recognise.
        using (var scope = factory.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", scope.ServiceProvider.GetRequiredService<JwtFactory>().Create(42));

        // Act
        var resp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Ada Lovelace", text = "Logs must reach App Insights." }));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);

        // The log pipeline belongs to this host only, so it holds exactly one QuoteRepository
        // "Created quote" record. (Spans are different: ActivitySources are process-wide, so
        // parallel tests' POST /api/quotes spans land in `spans` too.)
        var created = logs.Snapshot().Should().ContainSingle(r =>
                r.CategoryName == "QuotesApi.Repositories.QuoteRepository",
            "the domain log must reach the OpenTelemetry log pipeline").Subject;

        // The server span is exported when the request completes, just after the response,
        // so poll for up to 5 seconds instead of checking once.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!spans.Snapshot().Any(a => IsPostQuotesServerSpan(a) && a.TraceId == created.TraceId)
               && DateTime.UtcNow < deadline)
            await Task.Delay(20);

        // Assert: the log belongs to the trace of this exact request.
        spans.Snapshot().Should().ContainSingle(
            a => IsPostQuotesServerSpan(a) && a.TraceId == created.TraceId,
            "the log must carry the trace id of the POST /api/quotes request it was written in");

        // The structured values are exported as separate fields, so they can be queried in KQL.
        var attrs = created.Attributes!.ToDictionary(a => a.Key, a => a.Value);
        attrs.Should().ContainKey("QuoteId");
        attrs.Should().ContainKey("UserId").WhoseValue.Should().Be("42");
        created.SpanId.Should().NotBe(default(ActivitySpanId));

        // The actual bug: the Azure Monitor exporter drops trace-correlated logs unless the
        // flags are exactly Recorded. Recorded | RandomTraceId must be normalised first.
        created.TraceFlags.Should().Be(ActivityTraceFlags.Recorded,
            "Azure Monitor's trace-based log sampler drops any other value, e.g. Recorded | RandomTraceId");
    }

    // True for the server-side span of a POST /api/quotes request (OpenTelemetry HTTP tag names).
    private static bool IsPostQuotesServerSpan(Activity a) =>
        a.Kind == ActivityKind.Server &&
        a.GetTagItem("http.request.method") as string == "POST" &&
        a.GetTagItem("url.path") as string == "/api/quotes";

    // Exporters add from request threads while the test reads: guard both sides.
    // A plain list is not thread-safe; Snapshot() returns a copy that is safe to query.
    private sealed class LockedCollection<T> : Collection<T>
    {
        protected override void InsertItem(int index, T item)
        {
            lock (this) base.InsertItem(index, item);
        }

        public List<T> Snapshot()
        {
            lock (this) return this.ToList();
        }
    }
}
