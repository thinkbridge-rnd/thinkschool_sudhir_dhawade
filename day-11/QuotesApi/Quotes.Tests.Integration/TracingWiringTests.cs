using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using QuotesApi.Observability;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration;

// End-to-end check of Program.cs's tracing pipeline (with an in-memory exporter in
// place of OTLP): the custom span is actually picked up by AddSource, it sits in
// the request's trace, and the TraceId Serilog writes equals that OTel trace id.
//
// Why: RefreshTokenTracingTests proves the service CREATES the span, but in production a
// span is only exported if Program.cs registers its source name. A typo there drops every
// custom span silently. And if the log TraceId differs from the trace's id, you cannot jump
// from a log line to its trace in the monitoring tool.
public class TracingWiringTests
{
    // Log in, then refresh. Check the exported trace of the refresh request contains the
    // server span and, as its child, the "rotate-refresh-token" span tagged "rotated", and
    // that this trace id is the TraceId in the request's Serilog summary line.
    [Fact]
    public async Task Refresh_ExportsRotateSpanInRequestTrace_AndLogTraceIdMatches()
    {
        // Arrange: capture logs (Serilog sink) and exported spans (in-memory exporter).
        var sink = new CapturingSink();
        var exported = new LockedActivities();
        using var baseFactory = new IntegrationFactory();
        await using var factory = baseFactory.WithWebHostBuilder(b => b
            .ConfigureTestServices(s =>
            {
                s.AddSingleton<ILogEventSink>(sink);
                s.ConfigureOpenTelemetryTracerProvider(t => t.AddInMemoryExporter(exported));
            }));
        var client = factory.CreateClient();

        var login = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        var refreshToken = JsonDocument.Parse(await login.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshToken").GetString()!;

        // Act
        var resp = await client.PostAsync("/api/auth/refresh", Helpers.Json(new { refreshToken }));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        // The summary log line and the server span both complete after the response,
        // so poll for up to 5 seconds until both are there.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        string? logTraceId = null;
        while (DateTime.UtcNow < deadline)
        {
            logTraceId = RefreshSummaryTraceId(sink);
            if (logTraceId is not null && exported.Snapshot().Any(a =>
                    a.TraceId.ToHexString() == logTraceId && a.Kind == ActivityKind.Server))
                break;
            await Task.Delay(20);
        }

        // Assert
        logTraceId.Should().NotBeNullOrEmpty();
        // Other hosts in this test run share the process-wide ActivitySources, so only
        // look at the trace that this request's log line points to.
        var trace = exported.Snapshot().Where(a => a.TraceId.ToHexString() == logTraceId).ToList();

        var server = trace.Should().ContainSingle(a => a.Kind == ActivityKind.Server,
            "ASP.NET Core instrumentation exports the request span under the log's TraceId").Subject;
        var rotate = trace.Should().ContainSingle(a => a.OperationName == Telemetry.RotateRefreshTokenSpan,
            "AddSource(\"QuotesApi\") must match Telemetry.Source or the custom span is dropped").Subject;

        // The custom span comes from the app's source and is a direct child of the request span.
        rotate.Source.Name.Should().Be(Telemetry.ServiceName);
        rotate.ParentSpanId.Should().Be(server.SpanId);
        rotate.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.Rotated);
        rotate.GetTagItem(Telemetry.UserIdTag).Should().NotBeNull();
    }

    // The exporter adds from the request thread while the test reads: guard both sides.
    // Snapshot() returns a copy that is safe to query.
    private sealed class LockedActivities : Collection<Activity>
    {
        protected override void InsertItem(int index, Activity item)
        {
            lock (this) base.InsertItem(index, item);
        }

        public List<Activity> Snapshot()
        {
            lock (this) return this.ToList();
        }
    }

    // Finds the request summary line for /api/auth/refresh and returns its TraceId,
    // or null if it has not been written yet.
    private static string? RefreshSummaryTraceId(CapturingSink sink) =>
        sink.Events
            .Where(e => e.MessageTemplate.Text.StartsWith("HTTP {RequestMethod} {RequestPath}")
                     && e.Properties.TryGetValue("RequestPath", out var p)
                     && ((ScalarValue)p).Value as string == "/api/auth/refresh"
                     && e.Properties.ContainsKey("TraceId"))
            .Select(e => ((ScalarValue)e.Properties["TraceId"]).Value as string)
            .FirstOrDefault();

    // In-memory Serilog sink (picked up by ReadFrom.Services in Program.cs).
    private sealed class CapturingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}
