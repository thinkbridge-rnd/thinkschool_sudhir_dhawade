using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

// What happens when a user gives up on a slow request (closes the tab, presses cancel)?
// ASP.NET Core cancels the request's CancellationToken and the running code throws
// OperationCanceledException. Without special handling, the global exception handler would
// log it as an error and record a 500, so dashboards and alerts would blame the server for
// something the client did. Program.cs catches this case, logs a WARNING
// "Client disconnected" and sets the non-standard status 499 ("client closed request").
public class ClientDisconnectTests
{
    // Simulate a client that disconnects while the server is busy in the database, and check
    // the server records 499 (not 500) and logs a "Client disconnected" warning.
    [Fact]
    public async Task GetQuotes_ClientAbortsRequest_Returns499AndLogsClientDisconnected()
    {
        // Arrange: repository blocks until the request's CancellationToken fires.
        // `entered` lets the test know the server has really reached the repository.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repo = new StubQuoteRepository(async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return ([], 0);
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
                s.AddScoped<IQuoteRepository>(_ => repo);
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

        // Assert
        finalStatus.Should().Be(499);
        logs.Entries.Should().Contain(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("Client disconnected"));
    }
}
