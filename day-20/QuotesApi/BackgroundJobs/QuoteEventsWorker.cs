using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.BackgroundJobs;

// Reads the email and audit subscriptions. Each one gets its own copy of every event.
public sealed class QuoteEventsWorker(
    ServiceBusClient client,
    IServiceScopeFactory scopeFactory,
    EmailSender emailSender,
    ILogger<QuoteEventsWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var email = CreateProcessor("email", emailSender.SendAsync);
        await using var audit = CreateProcessor("audit", WriteAuditLineAsync);

        try
        {
            await email.StartProcessingAsync(stoppingToken);
            await audit.StartProcessingAsync(stoppingToken);
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }

        // Takes no new messages and waits until the current ones are finished.
        await Task.WhenAll(email.StopProcessingAsync(), audit.StopProcessingAsync());
    }

    // The subscription name is also the handler name in ProcessedMessages.
    private ServiceBusProcessor CreateProcessor(string subscription, Func<QuoteCreatedEvent, Task> work)
    {
        var processor = client.CreateProcessor(QuoteEventPublisher.TopicName, subscription,
            new ServiceBusProcessorOptions { MaxConcurrentCalls = 1, AutoCompleteMessages = false });

        processor.ProcessMessageAsync += args => HandleAsync(args, subscription, work);
        processor.ProcessErrorAsync += args =>
        {
            logger.LogError(args.Exception, "Service Bus error in {Handler} ({ErrorSource})",
                subscription, args.ErrorSource);
            return Task.CompletedTask;
        };

        return processor;
    }

    // args.CancellationToken is not used on purpose: it fires on shutdown and would cut off
    // the current message.
    private async Task HandleAsync(
        ProcessMessageEventArgs args, string handler, Func<QuoteCreatedEvent, Task> work)
    {
        var message = args.Message;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            if (await db.ProcessedMessages.AnyAsync(
                    p => p.MessageId == message.MessageId && p.Handler == handler))
            {
                logger.LogInformation("{Handler}: duplicate skipped, message {MessageId}",
                    handler, message.MessageId);
            }
            else
            {
                var quoteCreated = message.Body.ToObjectFromJson<QuoteCreatedEvent>()
                    ?? throw new InvalidOperationException("The message body is empty.");

                await work(quoteCreated);

                // Saved after the work: a crash in between repeats the work instead of losing it.
                db.ProcessedMessages.Add(new ProcessedMessage
                {
                    MessageId = message.MessageId,
                    Handler = handler
                });
                await db.SaveChangesAsync();
                logger.LogInformation("{Handler}: done, message {MessageId}", handler, message.MessageId);
            }

            await args.CompleteMessageAsync(message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Handler} failed for message {MessageId}, delivery count {DeliveryCount}",
                handler, message.MessageId, message.DeliveryCount);

            // Gives the message back, so Service Bus delivers it again.
            await args.AbandonMessageAsync(message);
        }
    }

    private Task WriteAuditLineAsync(QuoteCreatedEvent quoteCreated)
    {
        logger.LogInformation("Audit: quote {QuoteId} by {Author} was created",
            quoteCreated.QuoteId, quoteCreated.Author);
        return Task.CompletedTask;
    }
}
