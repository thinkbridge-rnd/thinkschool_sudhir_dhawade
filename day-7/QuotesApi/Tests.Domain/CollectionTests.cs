using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

public class CollectionTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // 1. Empty name throws
    // Collection requires name between 3 and 80 characters.
    // An empty string violates the minimum length invariant.
    [Fact]
    public void Empty_name_throws()
    {
        var act = () => new Collection("", "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // 2. Name longer than 80 characters throws
    // NameMaxLength = 80, so 81 characters must be rejected.
    [Fact]
    public void Name_over_80_chars_throws()
    {
        var longName = new string('a', 81);

        var act = () => new Collection(longName, "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // 3. 51st item throws
    // MaxItems = 50. Adding the 51st quote must be rejected.
    [Fact]
    public void Adding_51st_item_throws()
    {
        var collection = new Collection("My Quotes", "owner1");
        for (var i = 1; i <= 50; i++)
            collection.AddItem(i, Now);

        var act = () => collection.AddItem(51, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // 4. Duplicate quote ID throws
    // A quote can only appear once in a collection.
    [Fact]
    public void Duplicate_quote_id_throws()
    {
        var collection = new Collection("My Quotes", "owner1");
        collection.AddItem(1, Now);

        var act = () => collection.AddItem(1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // 5. Removing a non-existent item throws
    // RemoveItem must reject a quoteId that was never added.
    [Fact]
    public void Removing_nonexistent_item_throws()
    {
        var collection = new Collection("My Quotes", "owner1");

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // 6. Adding then removing leaves zero items
    // State test: after one add and one remove the Items list must be empty.
    [Fact]
    public void Add_then_remove_leaves_zero_items()
    {
        var collection = new Collection("My Quotes", "owner1");
        collection.AddItem(1, Now);

        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }
}
