using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

public class ClientDisconnectTests
{
    [Fact]
    public async Task GetQuotes_ClientAbortsRequest_Returns499AndLogsClientDisconnected()
    {
        // Arrange: repository blocks until the request's CancellationToken fires.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repo = new StubQuoteRepository(async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return ([], 0);
        });
        var recorder = new FinalStatusRecorder();
        var logs = new CapturingLoggerProvider();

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
