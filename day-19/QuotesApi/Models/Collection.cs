namespace QuotesApi.Models;

// Aggregate root: items change only through AddItem/RemoveItem, so the rules can't be
// bypassed. A broken rule throws CollectionRuleViolationException (-> 400).
public class Collection
{
    public const int NameMinLength = 3;
    public const int NameMaxLength = 80;
    public const int MaxItems = 50;

    // EF reads and writes this field directly (see AppDbContext).
    private readonly List<CollectionItem> _items = [];

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string OwnerId { get; private set; } = string.Empty;

    public IReadOnlyList<CollectionItem> Items => _items.AsReadOnly();

    private Collection() { }

    public Collection(string name, string ownerId)
    {
        if (string.IsNullOrWhiteSpace(ownerId))
            throw new CollectionRuleViolationException("OwnerId is required.");

        Rename(name);
        OwnerId = ownerId.Trim();
    }

    // Length is checked after trimming, so "  ab  " is rejected.
    public void Rename(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length < NameMinLength || trimmed.Length > NameMaxLength)
            throw new CollectionRuleViolationException(
                $"Collection name must be between {NameMinLength} and {NameMaxLength} characters.");

        Name = trimmed;
    }

    // Does not check that the quote exists; the endpoint does that.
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

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(i => i.QuoteId == quoteId)
            ?? throw new CollectionRuleViolationException(
                $"Quote {quoteId} is not in this collection.");

        _items.Remove(item);
    }
}
