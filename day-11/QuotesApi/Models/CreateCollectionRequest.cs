namespace QuotesApi.Models;

// JSON body of POST /api/collections, e.g. { "name": "Stoic quotes", "ownerId": "5" }.
// Both fields are nullable so a missing field gives a clear 400 instead of a crash.
public record CreateCollectionRequest(
    string? Name,
    string? OwnerId
);
