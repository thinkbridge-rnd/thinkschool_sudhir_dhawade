namespace QuotesApi.Models;

// One row = one "quote created" event. Saved together with its quote; OutboxRelay sends it.
public class OutboxMessage
{
    public int Id { get; set; }

    public int QuoteId { get; set; }

    public Quote Quote { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; } // null = not sent yet
}
