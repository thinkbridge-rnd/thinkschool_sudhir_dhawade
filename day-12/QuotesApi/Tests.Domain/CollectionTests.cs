using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

// Note: Quotes.Tests.Unit/CollectionTests.cs covers the same rules, so these are mostly duplicates.
public class CollectionTests
{
    // Any timestamp works here; the tests only check rules, not dates.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // A blank name would show up as an empty entry in the UI.
    [Fact]
    public void Empty_name_throws()
    {
        var act = () => new Collection("", "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Long names break the UI layout and the database column size.
    [Fact]
    public void Name_over_80_chars_throws()
    {
        var longName = new string('a', 81);

        var act = () => new Collection(longName, "owner1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Stops a single collection from growing without limit.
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

    [Fact]
    public void Add_then_remove_leaves_zero_items()
    {
        var collection = new Collection("My Quotes", "owner1");
        collection.AddItem(1, Now);

        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }
}
