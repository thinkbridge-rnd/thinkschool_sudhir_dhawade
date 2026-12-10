using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit;

public class QuoteCreateTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // --- success path ---

    [Fact]
    public void Create_ValidInputs_ReturnsSuccessResult()
    {
        var result = Quote.Create("Seneca", "Luck is preparation meeting opportunity.", Now, "user-1");

        result.IsSuccess.Should().BeTrue();
        result.Error.Should().BeNull();
    }

    [Fact]
    public void Create_ValidInputs_SetsAuthorAndText()
    {
        var result = Quote.Create("Seneca", "Luck is preparation meeting opportunity.", Now, "user-1");

        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Luck is preparation meeting opportunity.");
    }

    [Fact]
    public void Create_ValidInputs_SetsCreatedAt()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-1");

        result.Value!.CreatedAt.Should().Be(Now);
    }

    [Fact]
    public void Create_ValidInputs_SetsOwnerId()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-42");

        result.Value!.OwnerId.Should().Be("user-42");
    }

    [Fact]
    public void Create_ValidInputs_TrimsAuthorAndText()
    {
        var result = Quote.Create("  Seneca  ", "  Text.  ", Now, "user-1");

        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Text.");
    }

    [Fact]
    public void Create_ValidInputs_IsDeletedIsFalse()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-1");

        result.Value!.IsDeleted.Should().BeFalse();
    }

    // --- author validation ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankAuthor_ReturnsFailure(string? author)
    {
        var result = Quote.Create(author!, "Text.", Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Author");
    }

    [Fact]
    public void Create_AuthorExceeds200Chars_ReturnsFailure()
    {
        var longAuthor = new string('A', 201);

        var result = Quote.Create(longAuthor, "Text.", Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Author");
    }

    [Fact]
    public void Create_AuthorExactly200Chars_ReturnsSuccess()
    {
        var maxAuthor = new string('A', 200);

        var result = Quote.Create(maxAuthor, "Text.", Now, "user-1");

        result.IsSuccess.Should().BeTrue();
    }

    // --- text validation ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankText_ReturnsFailure(string? text)
    {
        var result = Quote.Create("Seneca", text!, Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Text");
    }

    [Fact]
    public void Create_TextExceeds1000Chars_ReturnsFailure()
    {
        var longText = new string('x', 1001);

        var result = Quote.Create("Seneca", longText, Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Text");
    }

    [Fact]
    public void Create_TextExactly1000Chars_ReturnsSuccess()
    {
        var maxText = new string('x', 1000);

        var result = Quote.Create("Seneca", maxText, Now, "user-1");

        result.IsSuccess.Should().BeTrue();
    }

    // --- ownerId validation ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankOwnerId_ReturnsFailure(string? ownerId)
    {
        var result = Quote.Create("Seneca", "Text.", Now, ownerId!);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("OwnerId");
    }

    // --- soft delete ---

    [Fact]
    public void SoftDelete_SetsIsDeletedTrue()
    {
        var quote = Quote.Create("Seneca", "Text.", Now, "user-1").Value!;

        quote.SoftDelete();

        quote.IsDeleted.Should().BeTrue();
    }
}
