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

// All Serilog events of one request must share one TraceId, or its story can't be rebuilt.
public class LogCorrelationTests
{
    [Fact]
    public async Task PostQuote_AllLogEventsFromOneRequest_ShareSameTraceId()
    {
        // A Serilog sink in DI is picked up by ReadFrom.Services(services).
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

        var resp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Ada Lovelace", text = "Correlate all the things." }));
        resp.StatusCode.Should().Be(HttpStatusCode.Created);

        // The summary line is written after the response is handed back, so wait for it
        // (poll for up to 5 seconds).
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!sink.Events.Any(IsRequestSummary) && DateTime.UtcNow < deadline)
            await Task.Delay(20);

        var requestEvents = sink.Events
            .Where(e => e.Properties.ContainsKey("TraceId"))
            .ToList();

        requestEvents.Should().HaveCountGreaterThanOrEqualTo(2);
        requestEvents
            .Select(e => ((ScalarValue)e.Properties["TraceId"]).Value as string)
            .Distinct()
            .Should().ContainSingle()
            .Which.Should().NotBeNullOrEmpty();

        // Structured: QuoteId and UserId are separate searchable fields.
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
