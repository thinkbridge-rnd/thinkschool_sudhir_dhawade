using QuotesApi.Models;

namespace QuotesApi.Repositories;

// Lookups take id AND ownerId: a collection is only found for its own owner.
public interface ICollectionRepository
{
    // Change-tracked: changes made to it are saved by UpdateAsync.
    Task<Collection?> GetByIdAsync(
        int id,
        string ownerId,
        CancellationToken cancellationToken);

    Task<Collection> AddAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken);

    // Not used by any endpoint.
    Task<bool> DeleteAsync(
        int id,
        string ownerId,
        CancellationToken cancellationToken);

    // Any owner's collection counts. Used to block deleting a quote that is still in use.
    Task<bool> IsQuoteInUseAsync(
        int quoteId,
        CancellationToken cancellationToken);
}
