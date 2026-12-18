namespace QuotesApi.Models;

// JSON body of POST /api/collections/{id}/items, e.g. { "quoteId": 7 }.
public record AddCollectionItemRequest(
    int QuoteId
);
