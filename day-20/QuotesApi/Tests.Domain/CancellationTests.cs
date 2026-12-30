using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Tests.Domain;

// Proves that when a client gives up on a request (closes the browser tab, times out),
// the server stops the database work too, instead of finishing a query nobody will read.
// This only works if the CancellationToken is passed from the endpoint down to the
// repository. If one layer forgets to pass "ct", the server keeps wasting work.

// A fake repository whose GetByIdAsync waits forever until the CancellationToken fires.
// Every other method does nothing, because the test only calls the GET endpoint.
public sealed class BlockingRepo : ICollectionRepository
{
    // Set when GetByIdAsync starts, so the test never cancels too early.
    // RunContinuationsAsynchronously: waiters don't run inside TrySetResult (avoids deadlocks).
    public TaskCompletionSource Entered { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Completed when the repository sees the cancellation. The test waits for this.
    public TaskCompletionSource Cancelled { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<Collection?> GetByIdAsync(int id, string ownerId, CancellationToken ct)
    {
        Entered.TrySetResult();
        try
        {
            // Waits forever. The only way out is "ct" being cancelled.
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            Cancelled.TrySetResult();
            throw;
        }
        return null;
    }

    public Task<Collection> AddAsync(Collection c, CancellationToken ct) =>
        Task.FromResult(c);

    public Task UpdateAsync(Collection c, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<bool> DeleteAsync(int id, string ownerId, CancellationToken ct) =>
        Task.FromResult(false);

    public Task<bool> IsQuoteInUseAsync(int quoteId, CancellationToken ct) =>
        Task.FromResult(false);
}

public class CancellationTests
{
    // Cancel only after the repo has started. If the token never reaches it, the last
    // WaitAsync times out after 5 seconds and the test fails.
    [Fact]
    public async Task Cancelling_request_stops_repository_work()
    {
        // ConfigureTestServices runs after Program.cs, so this repo replaces the real one; the
        // lambda returns the same instance, so the test can watch its signals.
        var repo = new BlockingRepo();
        await using var factory = new CustomWebApplicationFactory()
            .WithWebHostBuilder(b =>
                b.ConfigureTestServices(s =>
                    s.AddScoped<ICollectionRepository>(_ => repo)));

        using var cts = new CancellationTokenSource();
        var client = factory.CreateClient();

        // Start the request without awaiting it. It will block inside BlockingRepo.GetByIdAsync.
        var request = client.GetAsync("/api/collections/1?ownerId=test-user", cts.Token);

        // Wait until the repo signals it has started, then cancel.
        await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        // The client side throws, because we cancelled its token.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        // The server side was cancelled too. This proves the token went through the
        // whole chain: client -> server (HttpContext.RequestAborted) -> endpoint -> repo.
        await repo.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
