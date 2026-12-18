namespace QuotesApi.Models;

// One entry in a Collection: "quote 7, added at 10:15".
//
// A "value object": it has no id of its own and can't change after it's created. Two items
// with the same values are considered equal (that's what a record gives you).
// It only exists as part of a Collection; EF Core stores it in the CollectionItems table.
public sealed record CollectionItem
{
    public int QuoteId { get; }

    // UTC time the quote was added. A DateTime here, while the other models use
    // DateTimeOffset.
    public DateTime AddedAt { get; }

    public CollectionItem(int quoteId, DateTime addedAt)
    {
        // Database ids start at 1, so 0 or a negative id can't be a real quote.
        if (quoteId <= 0)
            throw new CollectionRuleViolationException(
                "QuoteId must be a positive number.");

        QuoteId = quoteId;
        AddedAt = addedAt;
    }
}
