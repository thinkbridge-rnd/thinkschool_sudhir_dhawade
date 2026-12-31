using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using QuotesApi.Data;
using QuotesApi.Features.Quotes;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

// Soft-deleted quotes are hidden by the global query filter in AppDbContext.
public class QuoteRepository(
    AppDbContext db,
    HybridCache cache,
    ILogger<QuoteRepository> logger) : IQuoteRepository
{
    public async Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(
        int page, int size, CancellationToken ct)
    {
        var total = await db.Quotes.CountAsync(ct);

        // A fixed order is required for paging, or pages can overlap or skip rows.
        var items = await db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<Quote?> GetByIdAsync(int id, CancellationToken ct)
    {
        // Not tracked: call UpdateAsync to save changes.
        return await db.Quotes
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id, ct);
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken ct)
    {
        db.Quotes.Add(quote);

        // One SaveChanges = one transaction: the quote and its event are saved together or not at
        // all. The navigation is used because quote.Id doesn't exist yet; EF fills in QuoteId.
        db.OutboxMessages.Add(new OutboxMessage { Quote = quote, CreatedAt = quote.CreatedAt });

        await db.SaveChangesAsync(ct);
        await ClearListCacheAsync();

        logger.LogInformation(
            "Created quote {QuoteId} for user {UserId}", quote.Id, quote.OwnerId);

        return quote;
    }

    public async Task UpdateAsync(Quote quote, CancellationToken ct)
    {
        // The quote is untracked, so Update() attaches it and writes the whole row.
        db.Quotes.Update(quote);
        await db.SaveChangesAsync(ct);
        await ClearListCacheAsync();
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);

        if (quote is null)
            return false;

        db.Quotes.Remove(quote);
        await db.SaveChangesAsync(ct);
        await ClearListCacheAsync();

        logger.LogInformation("Deleted quote with ID {QuoteId}", id);

        return true;
    }

    // The quote is already saved here, so a client disconnect must not skip this (hence
    // CancellationToken.None) and a Redis failure must not fail the request.
    private async Task ClearListCacheAsync()
    {
        try
        {
            await cache.RemoveByTagAsync(GetQuotesQuery.CacheTag, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not clear the cached quote list; it may be stale until it expires");
        }
    }
}
