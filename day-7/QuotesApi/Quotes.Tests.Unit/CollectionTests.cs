using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit;

public class CollectionTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // --- constructor ---

    [Fact]
    public void Constructor_ValidInputs_SetsNameAndOwnerId()
    {
        var collection = new Collection("My Favourites", "user-1");

        collection.Name.Should().Be("My Favourites");
        collection.OwnerId.Should().Be("user-1");
    }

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

    [Fact]
    public void Constructor_NameTooLong_Throws()
    {
        var longName = new string('x', Collection.NameMaxLength + 1);

        var act = () => new Collection(longName, "user-1");

        act.Should().Throw<CollectionRuleViolationException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankOwnerId_Throws(string? ownerId)
    {
        var act = () => new Collection("My Favourites", ownerId!);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // --- AddItem ---

    [Fact]
    public void AddItem_NewQuoteId_AddsToItems()
    {
        var collection = new Collection("My Favourites", "user-1");

        collection.AddItem(1, Now);

        collection.Items.Should().ContainSingle(i => i.QuoteId == 1);
    }

    [Fact]
    public void AddItem_DuplicateQuoteId_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");
        collection.AddItem(1, Now);

        var act = () => collection.AddItem(1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    [Fact]
    public void AddItem_AtMaxCapacity_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");
        for (int i = 1; i <= Collection.MaxItems; i++)
            collection.AddItem(i, Now);

        var act = () => collection.AddItem(Collection.MaxItems + 1, Now);

        act.Should().Throw<CollectionRuleViolationException>();
    }

    // --- RemoveItem ---

    [Fact]
    public void RemoveItem_ExistingQuoteId_RemovesFromItems()
    {
        var collection = new Collection("My Favourites", "user-1");
        collection.AddItem(1, Now);

        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }

    [Fact]
    public void RemoveItem_NonExistentQuoteId_Throws()
    {
        var collection = new Collection("My Favourites", "user-1");

        var act = () => collection.RemoveItem(99);

        act.Should().Throw<CollectionRuleViolationException>();
    }
}
