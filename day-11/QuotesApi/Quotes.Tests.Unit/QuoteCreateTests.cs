using FluentAssertions;
using QuotesApi.Models;

namespace Quotes.Tests.Unit;

// Unit tests for Quote.Create, the only way to make a new Quote.
// Instead of throwing, Create returns a Result: IsSuccess + Value when the input is
// valid, or IsSuccess = false + an Error message. The API turns that message into a 400
// response. Rules: Author 1-200 characters, Text 1-1000 characters, OwnerId required,
// and spaces around values are trimmed.
// [Theory] + [InlineData(...)]: xUnit runs the same test once for each InlineData value.
public class QuoteCreateTests
{
    // A fixed time, so CreatedAt can be compared exactly.
    private static readonly DateTimeOffset Now =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    // --- success path ---

    // Valid input must give a success with no error.
    [Fact]
    public void Create_ValidInputs_ReturnsSuccessResult()
    {
        var result = Quote.Create("Seneca", "Luck is preparation meeting opportunity.", Now, "user-1");

        result.IsSuccess.Should().BeTrue();
        result.Error.Should().BeNull();
    }

    // The values we pass in are the values stored.
    [Fact]
    public void Create_ValidInputs_SetsAuthorAndText()
    {
        var result = Quote.Create("Seneca", "Luck is preparation meeting opportunity.", Now, "user-1");

        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Luck is preparation meeting opportunity.");
    }

    // CreatedAt comes from the "now" parameter, not the system clock, so it can be
    // controlled (the app passes IClock.UtcNow).
    [Fact]
    public void Create_ValidInputs_SetsCreatedAt()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-1");

        result.Value!.CreatedAt.Should().Be(Now);
    }

    // OwnerId is what the "delete only your own quote" rule checks. If it were not
    // stored, nobody could delete their own quotes.
    [Fact]
    public void Create_ValidInputs_SetsOwnerId()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-42");

        result.Value!.OwnerId.Should().Be("user-42");
    }

    // Spaces typed by mistake must not be saved (they would break search and display).
    [Fact]
    public void Create_ValidInputs_TrimsAuthorAndText()
    {
        var result = Quote.Create("  Seneca  ", "  Text.  ", Now, "user-1");

        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("Text.");
    }

    // A new quote must start as "not deleted"; otherwise it would be treated as deleted
    // from the moment it is created.
    [Fact]
    public void Create_ValidInputs_IsDeletedIsFalse()
    {
        var result = Quote.Create("Seneca", "Text.", Now, "user-1");

        result.Value!.IsDeleted.Should().BeFalse();
    }

    // --- author validation ---

    // A quote with no author must be refused. null, empty and spaces-only all count as
    // blank. The error must mention "Author" so the user knows which field is wrong.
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

    // Boundary test: 201 characters is one over the limit and must fail...
    [Fact]
    public void Create_AuthorExceeds200Chars_ReturnsFailure()
    {
        var longAuthor = new string('A', 201);

        var result = Quote.Create(longAuthor, "Text.", Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Author");
    }

    // ...and exactly 200 must still pass. Together the two tests catch a ">" vs ">=" mistake.
    [Fact]
    public void Create_AuthorExactly200Chars_ReturnsSuccess()
    {
        var maxAuthor = new string('A', 200);

        var result = Quote.Create(maxAuthor, "Text.", Now, "user-1");

        result.IsSuccess.Should().BeTrue();
    }

    // --- text validation ---

    // A quote with no text must be refused. The error must mention "Text".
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

    // Boundary test: 1001 characters is one over the limit and must fail...
    [Fact]
    public void Create_TextExceeds1000Chars_ReturnsFailure()
    {
        var longText = new string('x', 1001);

        var result = Quote.Create("Seneca", longText, Now, "user-1");

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Text");
    }

    // ...and exactly 1000 must still pass.
    [Fact]
    public void Create_TextExactly1000Chars_ReturnsSuccess()
    {
        var maxText = new string('x', 1000);

        var result = Quote.Create("Seneca", maxText, Now, "user-1");

        result.IsSuccess.Should().BeTrue();
    }

    // --- ownerId validation ---

    // A quote without an owner could never be deleted by anyone (the ownership check
    // would always fail), so it must be refused.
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

    // "Soft delete" means the row stays in the database and is only marked IsDeleted = true,
    // so it can be restored and history is kept. This test only checks the flag.
    // (Note: QuoteRepository does not yet filter out soft-deleted quotes.)
    [Fact]
    public void SoftDelete_SetsIsDeletedTrue()
    {
        var quote = Quote.Create("Seneca", "Text.", Now, "user-1").Value!;

        quote.SoftDelete();

        quote.IsDeleted.Should().BeTrue();
    }
}
