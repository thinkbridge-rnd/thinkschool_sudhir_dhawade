namespace QuotesApi.Models;

// JSON body of POST /api/quotes, e.g. { "author": "Seneca", "text": "..." }.
// The owner is NOT part of the body; it comes from the caller's token.
// Both fields are nullable so a missing field gives a clear 400 instead of a crash.
public record CreateQuoteRequest(
    string? Author,
    string? Text
);
