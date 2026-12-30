using Azure.Messaging.ServiceBus;

namespace QuotesApi.BackgroundJobs;

// client is null when ServiceBus:Namespace is empty; publishing is then turned off.
public sealed class QuoteEventPublisher(
    ILogger<QuoteEventPublisher> logger,
    ServiceBusClient? client = null)
{
    public const string TopicName = "quote-events";

    // The SDK's own retries can take minutes; the POST request must not wait that long.
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    private readonly ServiceBusSender? _sender = client?.CreateSender(TopicName);

    // Never throws: the quote is already saved, so a failure only costs the event.
    // No request token on purpose: a client disconnect must not lose the event.
    public async Task PublishAsync(QuoteCreatedEvent quoteCreated)
    {
        if (_sender is null)
            return;

        try
        {
            var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(quoteCreated))
            {
                MessageId = $"quote-created-{quoteCreated.QuoteId}",
                ContentType = "application/json"
            };

            using var timeout = new CancellationTokenSource(PublishTimeout);
            // WaitAsync: the SDK can ignore the token while it is still connecting.
            await _sender.SendMessageAsync(message, timeout.Token).WaitAsync(timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Publishing the event for quote {QuoteId} failed", quoteCreated.QuoteId);
        }
    }
}
