namespace QuotesApi.Models;

// Value object: no id of its own, stored only as part of a Collection.
public sealed record CollectionItem
{
    public int QuoteId { get; }

    // DateTime (UTC), unlike the DateTimeOffset used in the other models.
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
