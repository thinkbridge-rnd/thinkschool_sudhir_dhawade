using Azure.Messaging.ServiceBus;

namespace QuotesApi.BackgroundJobs;

// Registered only when ServiceBus:Namespace is set. Used by OutboxRelay.
public sealed class QuoteEventPublisher(ServiceBusClient client)
{
    public const string TopicName = "quote-events";

    // The SDK's own retries can take minutes; one event must not block the relay that long.
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    private readonly ServiceBusSender _sender = client.CreateSender(TopicName);

    // Throws on failure (OperationCanceledException on timeout), so the relay knows to retry.
    public async Task PublishAsync(QuoteCreatedEvent quoteCreated)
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
}
