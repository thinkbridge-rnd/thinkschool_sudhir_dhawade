using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.BackgroundJobs;

// Sends unsent outbox rows to Service Bus. A row can be sent twice (e.g. a crash before SentAt
// is saved); the MessageId stays the same, so QuoteEventsWorker can skip the duplicate.
public sealed class OutboxRelay(
    IServiceScopeFactory scopeFactory,
    QuoteEventPublisher publisher,
    IClock clock,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private const int BatchSize = 20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await SendUnsentAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // E.g. the database is down. The next round tries again.
                    logger.LogError(ex, "Outbox: reading the unsent messages failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private async Task SendUnsentAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // IgnoreQueryFilters: the event of a soft-deleted quote must still be sent.
        var unsent = await db.OutboxMessages
            .IgnoreQueryFilters()
            .Include(o => o.Quote)
            .Where(o => o.SentAt == null)
            .OrderBy(o => o.Id)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        foreach (var message in unsent)
        {
            if (stoppingToken.IsCancellationRequested)
                return;

            try
            {   
                // // Crash test A: simulate a failure before publishing the event.
                // Environment.FailFast("CRASH TEST A: before publishing");

                var quote = message.Quote;
                await publisher.PublishAsync(new QuoteCreatedEvent(quote.Id, quote.Author, quote.Text));

                // Crash test B: simulate a failure after publishing but before marking as sent.
                //Environment.FailFast("CRASH TEST B: after publishing, before SentAt");


                // No stoppingToken on purpose: the event is out, so a shutdown must not stop
                // this save, or the event would be sent again.
                message.SentAt = clock.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);

                logger.LogInformation("Outbox: sent message {OutboxId} for quote {QuoteId}",
                    message.Id, message.QuoteId);
            }
            // Also catches OperationCanceledException: that is the publish timeout, not a shutdown.
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox: message {OutboxId} for quote {QuoteId} failed, will retry",
                    message.Id, message.QuoteId);
            }
        }
    }
}
