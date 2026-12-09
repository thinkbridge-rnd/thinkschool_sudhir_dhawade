using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Tests.Domain;

// A fake repository whose GetByIdAsync blocks until the CancellationToken fires.
// Every other method is a no-op — the test only exercises the GET endpoint.
public sealed class BlockingRepo : ICollectionRepository
{
    // Signals when the repo has started work — test waits for this before cancelling.
    public TaskCompletionSource Entered { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Signals when the repo received the cancellation — test asserts this.
    public TaskCompletionSource Cancelled { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<Collection?> GetByIdAsync(int id, string ownerId, CancellationToken ct)
    {
        Entered.TrySetResult();
        try
        {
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
    [Fact]
    public async Task Cancelling_request_stops_repository_work()
    {
        // Boot the real app but swap ICollectionRepository with BlockingRepo.
        var repo = new BlockingRepo();
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b =>
                b.ConfigureTestServices(s =>
                    s.AddScoped<ICollectionRepository>(_ => repo)));

        using var cts = new CancellationTokenSource();
        var client = factory.CreateClient();

        // Fire the request — it will block inside BlockingRepo.GetByIdAsync.
        var request = client.GetAsync("/api/collections/1?ownerId=test-user", cts.Token);

        // Wait until the repo signals it has started, then cancel.
        await repo.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        // Client throws because we cancelled its token.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        // The repo was also cancelled — proves the token flowed all the way through.
        await repo.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
