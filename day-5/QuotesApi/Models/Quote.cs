namespace QuotesApi.Models;

public class Quote
{
    public int Id { get; private set; }
    public string Author { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public bool IsDeleted { get; private set; }
    public string OwnerId { get; private set; } = string.Empty;

    private Quote() { } // for EF Core

    public static Result<Quote> Create(string author, string text, DateTimeOffset now, string ownerId)
    {
        if (string.IsNullOrWhiteSpace(author) || author.Length > 200)
            return Result<Quote>.Fail("Author must be between 1 and 200 characters.");

        if (string.IsNullOrWhiteSpace(text) || text.Length > 1000)
            return Result<Quote>.Fail("Text must be between 1 and 1000 characters.");

        if (string.IsNullOrWhiteSpace(ownerId))
            return Result<Quote>.Fail("OwnerId is required.");

        return Result<Quote>.Ok(new Quote
        {
            Author = author.Trim(),
            Text = text.Trim(),
            CreatedAt = now,
            OwnerId = ownerId
        });
    }

    public void SoftDelete() => IsDeleted = true;
}
