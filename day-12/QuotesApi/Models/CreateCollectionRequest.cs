namespace QuotesApi.Models;

// Nullable fields so a missing field gives a 400 instead of a crash.
public record CreateCollectionRequest(
    string? Name,
    string? OwnerId
);
