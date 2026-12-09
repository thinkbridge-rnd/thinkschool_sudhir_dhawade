namespace QuotesApi.Models;

public record CreateCollectionRequest(
    string? Name,
    string? OwnerId
);
