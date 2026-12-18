using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Services;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration;

// Log correlation: when a request goes wrong in production, you search the logs for its
// TraceId and expect to see EVERY line that request wrote. If some lines miss the TraceId
// (or carry a different one), you cannot put the story of one request back together.
// This test checks that all Serilog events from one request share the same TraceId.
public class LogCorrelationTests
{
    // POST one quote, capture every log event, and check: there are several request events,
    // they all have the same non-empty TraceId, and both the domain log ("Created quote")
    // and the request summary line ("HTTP POST /api/quotes ...") are among them.
    [Fact]
    public async Task PostQuote_AllLogEventsFromOneRequest_ShareSameTraceId()
    {
        // Arrange: a Serilog sink in DI is picked up by ReadFrom.Services(services).
        // A "sink" is where Serilog writes log events; this one keeps them in memory.
        var sink = new CapturingSink();
        using var baseFactory = new IntegrationFactory();
        await using var factory = baseFactory.WithWebHostBuilder(b => b
            .ConfigureTestServices(s => s.AddSingleton<ILogEventSink>(sink)));
        var client = factory.CreateClient();
        // Mint from the SAME host the request goes to (don't start baseFactory's host).
        using (var scope = factory.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", scope.ServiceProvider.GetRequiredService<JwtFactory>().Create(42));
        sink.Events.Clear(); // drop startup/migration noise

        // Act
        var resp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Ada Lovelace", text = "Correlate all the things." }));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);

        // The summary line is written after the response is handed back, so wait for it
        // (poll for up to 5 seconds).
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!sink.Events.Any(IsRequestSummary) && DateTime.UtcNow < deadline)
            await Task.Delay(20);

        // Assert: the request produced several events, all with one shared TraceId.
        var requestEvents = sink.Events
            .Where(e => e.Properties.ContainsKey("TraceId"))
            .ToList();

        requestEvents.Should().HaveCountGreaterThanOrEqualTo(2);
        requestEvents
            .Select(e => ((ScalarValue)e.Properties["TraceId"]).Value as string)
            .Distinct()
            .Should().ContainSingle()
            .Which.Should().NotBeNullOrEmpty();

        // Both the domain log (structured) and the request summary line are in that set.
        // "Structured" means QuoteId and UserId are separate searchable fields, not just text.
        var created = requestEvents.Should().ContainSingle(e =>
            e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}").Subject;
        created.Properties.Should().ContainKeys("QuoteId", "UserId");
        ((ScalarValue)created.Properties["UserId"]).Value.Should().Be("42");

        requestEvents.Should().Contain(e => IsRequestSummary(e));
    }

    // The one-line-per-request summary written by UseSerilogRequestLogging in Program.cs.
    private static bool IsRequestSummary(LogEvent e) =>
        e.MessageTemplate.Text.StartsWith("HTTP {RequestMethod} {RequestPath}");

    // In-memory Serilog sink; ConcurrentQueue because events arrive from several threads.
    private sealed class CapturingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}
