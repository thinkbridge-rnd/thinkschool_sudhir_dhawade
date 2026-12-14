namespace QuotesApi.Models;

// Value object: no identity of its own, immutable once created.
// Persisted as an EF Core owned type of Collection.
public sealed record CollectionItem
{
    public int QuoteId { get; }

    public DateTime AddedAt { get; }

    public CollectionItem(int quoteId, DateTime addedAt)
    {
        if (quoteId <= 0)
            throw new CollectionRuleViolationException(
                "QuoteId must be a positive number.");

        QuoteId = quoteId;
        AddedAt = addedAt;
    }
}
