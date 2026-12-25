using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit;

public class CollectionTests
{
    // A fixed time, so results are the same on every run.
    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_ValidInputs_SetsNameAndOwnerId()
    {
        var collection = new Collection("My Favourites", "user-1");

        collection.Name.Should().Be("My Favourites");
        collection.OwnerId.Should().Be("user-1");
    }

    // Extra spaces from a form must not be saved. Otherwise "user-1 " would not match
    // "user-1" when we check who owns the collection.
    [Fact]
    public void Constructor_TrimsWhitespace_FromNameAndOwnerId()
    {
        var collection = new Collection("  My Favourites  ", "  user-1  ");

        collection.Name.Should().Be("My Favourites");
        collection.OwnerId.Should().Be("user-1");
    }

    [Theory]
    [InlineData("ab")]           // too short (< 3)
    [InlineData("")]             // empty
    public void Constructor_NameTooShort_Throws(string name)
    {
        var act = () => new Collection(name, "user-1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // One character over NameMaxLength (80) is rejected. Using the constant keeps the
    // test correct if the limit changes.
    [Fact]
    public void Constructor_NameTooLong_Throws()
    {
        var longName = new string('x', Collection.NameMaxLength + 1);

        var act = () => new Collection(longName, "user-1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // A collection without an owner would belong to nobody, and nobody could ever
    // fetch it. null, empty and spaces-only are all rejected.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankOwnerId_Throws(string? ownerId)
    {
        var act = () => new Collection("My Favourites", ownerId!);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    [Fact]
    public void AddItem_NewQuoteId_AddsToItems()
    {
        var collection = new Collection("My Favourites", "user-1");

        collection.AddItem(1, Now);

        collection.Items.Should().ContainSingle(i => i.QuoteId == 1);
    }

    // The same quote twice would show up twice in the user's list.
    [Fact]
    public void AddItem_DuplicateQuoteId_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");
        collection.AddItem(1, Now);

        var act = () => collection.AddItem(1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // Fill the collection to MaxItems, then one more must be rejected. This stops a
    // single collection from growing without limit.
    [Fact]
    public void AddItem_AtMaxCapacity_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");
        for (int i = 1; i <= Collection.MaxItems; i++)
            collection.AddItem(i, Now);

        var act = () => collection.AddItem(Collection.MaxItems + 1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    [Fact]
    public void RemoveItem_ExistingQuoteId_RemovesFromItems()
    {
        var collection = new Collection("My Favourites", "user-1");
        collection.AddItem(1, Now);

        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }

    // Removing a quote that was never added is a mistake by the caller. It must be
    // reported, not silently ignored.
    [Fact]
    public void RemoveItem_NonExistentQuoteId_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<CollectionRuleViolationException>();
    }
}
