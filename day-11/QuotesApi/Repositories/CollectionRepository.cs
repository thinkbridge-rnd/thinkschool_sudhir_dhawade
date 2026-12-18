using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

// EF Core implementation of ICollectionRepository.
public class CollectionRepository(
    AppDbContext db,
    ILogger<CollectionRepository> logger) : ICollectionRepository
{
    // Change-tracked on purpose (no AsNoTracking): the endpoint changes the collection
    // (AddItem/RemoveItem), then calls UpdateAsync, and EF works out what to INSERT or DELETE.
    // The items are "owned" by the collection, so EF loads them automatically with it.
    // Matching on OwnerId too means a different owner simply gets null (-> 404).
    public async Task<Collection?> GetByIdAsync(
        int id, string ownerId, CancellationToken ct)
    {
        return await db.Collections
            .FirstOrDefaultAsync(c => c.Id == id && c.OwnerId == ownerId, ct);
    }

    public async Task<Collection> AddAsync(Collection collection, CancellationToken ct)
    {
        db.Collections.Add(collection);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Created collection {CollectionId} for owner {OwnerId}",
            collection.Id, collection.OwnerId);

        return collection;
    }

    public async Task UpdateAsync(Collection collection, CancellationToken ct)
    {
        // The collection is already tracked (loaded by GetByIdAsync), so saving is enough:
        // EF compares it with the loaded version and writes only the differences.
        // Note: there is no concurrency check. Two requests changing the same collection at
        // the same time can both succeed (e.g. pushing it past 50 items).
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Updated collection {CollectionId}, now {ItemCount} items",
            collection.Id, collection.Items.Count);
    }

    // Removes the collection; its items are removed with it. Not used by any endpoint today.
    public async Task<bool> DeleteAsync(int id, string ownerId, CancellationToken ct)
    {
        var collection = await GetByIdAsync(id, ownerId, ct);

        if (collection is null)
            return false;

        db.Collections.Remove(collection);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Deleted collection {CollectionId}", id);

        return true;
    }

    // Becomes one SQL EXISTS query over the CollectionItems table; no data is loaded.
    public async Task<bool> IsQuoteInUseAsync(int quoteId, CancellationToken ct)
    {
        return await db.Collections
            .AnyAsync(c => c.Items.Any(i => i.QuoteId == quoteId), ct);
    }
}
