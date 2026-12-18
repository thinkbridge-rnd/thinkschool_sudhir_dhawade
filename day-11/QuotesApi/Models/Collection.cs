namespace QuotesApi.Models;

// A named list of quotes owned by one user, like a playlist of favourite quotes.
//
// This is an "aggregate root" (a Domain-Driven Design term): the Collection guards its own
// rules, and the ONLY way to change its items is through its methods (AddItem/RemoveItem).
// Because outside code can't touch the item list directly, the rules can never be bypassed:
//   - Name must be 3-80 characters.
//   - OwnerId is required.
//   - At most 50 quotes.
//   - The same quote can't be added twice.
// Breaking a rule throws CollectionRuleViolationException, which GlobalExceptionHandler turns
// into a 400 Bad Request.
public class Collection
{
    public const int NameMinLength = 3;
    public const int NameMaxLength = 80;
    public const int MaxItems = 50;

    // The real list. Private, so only this class can add or remove items.
    // EF Core reads and writes it directly (configured in AppDbContext).
    private readonly List<CollectionItem> _items = [];

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string OwnerId { get; private set; } = string.Empty;

    // A read-only view of the items for outside code: it can look but not change.
    public IReadOnlyList<CollectionItem> Items => _items.AsReadOnly();

    // EF Core uses this to build a Collection from a database row.
    private Collection() { }

    public Collection(string name, string ownerId)
    {
        if (string.IsNullOrWhiteSpace(ownerId))
            throw new CollectionRuleViolationException("OwnerId is required.");

        Rename(name);
        OwnerId = ownerId.Trim();
    }

    // Sets the name after checking its length. Leading/trailing spaces are removed first,
    // so "  ab  " counts as 2 characters and is rejected.
    public void Rename(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length < NameMinLength || trimmed.Length > NameMaxLength)
            throw new CollectionRuleViolationException(
                $"Collection name must be between {NameMinLength} and {NameMaxLength} characters.");

        Name = trimmed;
    }

    // Adds a quote. addedAt is stored in UTC.
    // Does NOT check that the quote exists; the endpoint does that before calling this.
    public void AddItem(int quoteId, DateTimeOffset addedAt)
    {
        if (_items.Any(i => i.QuoteId == quoteId))
            throw new CollectionRuleViolationException(
                $"Quote {quoteId} is already in this collection.");

        if (_items.Count >= MaxItems)
            throw new CollectionRuleViolationException(
                $"A collection cannot contain more than {MaxItems} quotes.");

        _items.Add(new CollectionItem(quoteId, addedAt.UtcDateTime));
    }

    // Removes a quote from the collection; throws if it isn't there.
    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(i => i.QuoteId == quoteId)
            ?? throw new CollectionRuleViolationException(
                $"Quote {quoteId} is not in this collection.");

        _items.Remove(item);
    }
}
