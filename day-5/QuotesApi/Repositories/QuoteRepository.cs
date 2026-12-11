using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class QuoteRepository(
    AppDbContext db,
    ILogger<QuoteRepository> logger) : IQuoteRepository
{
    public async Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(
        int page, int size, CancellationToken ct)
    {
        var total = await db.Quotes.CountAsync(ct);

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
        return await db.Quotes
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id, ct);
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken ct)
    {
        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Created quote {QuoteId} for user {UserId}", quote.Id, quote.OwnerId);

        return quote;
    }

    public async Task UpdateAsync(Quote quote, CancellationToken ct)
    {
        db.Quotes.Update(quote);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);

        if (quote is null)
            return false;

        db.Quotes.Remove(quote);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Deleted quote with ID {QuoteId}", id);

        return true;
    }
}