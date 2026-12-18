using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

// Unit tests for the Collection domain model: its business rules ("invariants") must hold
// no matter which endpoint or service uses it. Each rule that is broken throws a
// CollectionRuleViolationException, which the API turns into a 4xx response.
// Note: Quotes.Tests.Unit/CollectionTests.cs covers the same rules (and a few more),
// so these tests are mostly duplicates.
public class CollectionTests
{
    // Any timestamp works here; the tests only check rules, not dates.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // A collection with no name would show up as a blank entry in the UI.
    // Name must be 3-80 characters after trimming, so "" is rejected.
    [Fact]
    public void Empty_name_throws()
    {
        var act = () => new Collection("", "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Long names would break the UI layout and the database column size.
    // NameMaxLength = 80, so 81 characters must be rejected.
    [Fact]
    public void Name_over_80_chars_throws()
    {
        var longName = new string('a', 81);

        var act = () => new Collection(longName, "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Stops a single collection from growing without limit.
    // MaxItems = 50: we fill it with 50 quotes, then the 51st must be rejected.
    [Fact]
    public void Adding_51st_item_throws()
    {
        var collection = new Collection("My Quotes", "owner1");
        for (var i = 1; i <= 50; i++)
            collection.AddItem(i, Now);

        var act = () => collection.AddItem(51, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // A quote can only appear once in a collection; otherwise users would see it twice.
    [Fact]
    public void Duplicate_quote_id_throws()
    {
        var collection = new Collection("My Quotes", "owner1");
        collection.AddItem(1, Now);

        var act = () => collection.AddItem(1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Removing a quote that was never added is a caller mistake. It must be reported,
    // not silently ignored.
    [Fact]
    public void Removing_nonexistent_item_throws()
    {
        var collection = new Collection("My Quotes", "owner1");

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Checks that RemoveItem really removes the item: after one add and one remove,
    // Items must be empty.
    [Fact]
    public void Add_then_remove_leaves_zero_items()
    {
        var collection = new Collection("My Quotes", "owner1");
        collection.AddItem(1, Now);

        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }
}
