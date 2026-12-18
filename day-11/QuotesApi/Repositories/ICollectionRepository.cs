using QuotesApi.Models;

namespace QuotesApi.Repositories;

// Everything the app can do with collections in the database.
// Lookups take both id and ownerId: a collection is only found for its own owner.
public interface ICollectionRepository
{
    // The collection (with its items), or null if it doesn't exist for this owner.
    // The result is change-tracked, so changes made to it are saved by UpdateAsync.
    Task<Collection?> GetByIdAsync(
        int id,
        string ownerId,
        CancellationToken cancellationToken);

    // Inserts a new collection and returns it with its generated Id.
    Task<Collection> AddAsync(
        Collection collection,
        CancellationToken cancellationToken);

    // Saves the changes made to a collection loaded with GetByIdAsync.
    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken);

    // Permanently removes a collection and its items. Returns false if not found.
    // Currently not used by any endpoint.
    Task<bool> DeleteAsync(
        int id,
        string ownerId,
        CancellationToken cancellationToken);

    // True if the quote is part of ANY collection (of any owner). Used to block deleting
    // a quote that a collection still refers to.
    Task<bool> IsQuoteInUseAsync(
        int quoteId,
        CancellationToken cancellationToken);
}
