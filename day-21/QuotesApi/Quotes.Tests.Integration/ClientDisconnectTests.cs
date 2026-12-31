using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using MediatR;
using QuotesApi.Features.Quotes;    

namespace Quotes.Tests.Integration;

// Program.cs turns a client disconnect into a warning + 499, so dashboards don't blame the
// server with a 500 for something the client did.
public class ClientDisconnectTests
{
    // Simulate a client that disconnects while the server is busy in the database, and check
    // the server records 499 (not 500) and logs a "Client disconnected" warning.
    [Fact]
    public async Task GetQuotes_ClientAbortsRequest_Returns499AndLogsClientDisconnected()
    {
        // The repository blocks until the request's token fires; `entered` says the server got there.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubGetQuotesHandler(async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new QuotesPage(1, 10, 0, []);
        });
        // FinalStatusRecorder and CapturingLoggerProvider are in TestDoubles.cs: they record
        // the server's final status code and every log line.
        var recorder = new FinalStatusRecorder();
        var logs = new CapturingLoggerProvider();

        // ConfigureTestServices runs after the app's own registrations, so this fake
        // repository replaces the real one.
        using var baseFactory = new IntegrationFactory();
        await using var factory = baseFactory.WithWebHostBuilder(b => b
            .ConfigureLogging(l => l.AddProvider(logs))
            .ConfigureTestServices(s =>
            {
                s.AddScoped<IRequestHandler<GetQuotesQuery, QuotesPage>>(_ => handler);
                s.AddSingleton<IStartupFilter>(recorder);
            }));
        var client = factory.CreateClient();
        using var cts = new CancellationTokenSource();

        // Act: start the request, wait until the server is inside the repo, then disconnect.
        // With the in-memory test server, cancelling the client's token aborts the request
        // on the server side too, just like a real dropped connection.
        var request = client.GetAsync("/api/quotes", cts.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cts.CancelAsync();
        await FluentActions.Awaiting(() => request).Should().ThrowAsync<OperationCanceledException>();
        var finalStatus = await recorder.Status.Task.WaitAsync(TimeSpan.FromSeconds(5));

        finalStatus.Should().Be(499);
        logs.Entries.Should().Contain(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("Client disconnected"));
    }
}
