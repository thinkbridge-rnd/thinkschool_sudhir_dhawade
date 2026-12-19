using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class CollectionRepository(
    AppDbContext db,
    ILogger<CollectionRepository> logger) : ICollectionRepository
{
    // Tracked on purpose: endpoints change the collection and UpdateAsync saves the diff.
    // Matching OwnerId too means another owner simply gets null (-> 404).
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
        // No concurrency check: two parallel updates can both succeed (e.g. past 50 items).
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Updated collection {CollectionId}, now {ItemCount} items",
            collection.Id, collection.Items.Count);
    }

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

    public async Task<bool> IsQuoteInUseAsync(int quoteId, CancellationToken ct)
    {
        return await db.Collections
            .AnyAsync(c => c.Items.Any(i => i.QuoteId == quoteId), ct);
    }
}
