namespace QuotesApi.Models;

// The owner is not in the body; it comes from the token. Nullable fields so a missing
// field gives a 400 instead of a crash.
public record CreateQuoteRequest(
    string? Author,
    string? Text
);
