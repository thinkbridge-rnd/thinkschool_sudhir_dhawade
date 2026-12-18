using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

// EF Core implementation of IQuoteRepository.
//
// Soft-deleted quotes (IsDeleted = true) never show up in these queries: AppDbContext has a
// global query filter that adds "WHERE IsDeleted = 0" to every query on Quotes.
public class QuoteRepository(
    AppDbContext db,
    ILogger<QuoteRepository> logger) : IQuoteRepository
{
    public async Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(
        int page, int size, CancellationToken ct)
    {
        // Two queries: one COUNT for the total, one for the rows of the requested page.
        var total = await db.Quotes.CountAsync(ct);

        // AsNoTracking: read-only query, so EF doesn't need to keep a copy of each row to
        // detect changes. Faster and uses less memory.
        // OrderBy is required for paging: without a fixed order, SQL may return rows in any
        // order, and pages could overlap or skip rows.
        // Skip/Take become OFFSET/FETCH in SQL: page 3 of size 10 skips 20 rows, takes 10.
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
        // Not tracked. To save a change to this object, call UpdateAsync.
        return await db.Quotes
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == id, ct);
    }

    public async Task<Quote> AddAsync(Quote quote, CancellationToken ct)
    {
        db.Quotes.Add(quote);
        // INSERT. Afterwards quote.Id holds the id SQL Server generated.
        await db.SaveChangesAsync(ct);

        // Structured logging: QuoteId and UserId are saved as separate fields, not just text,
        // so you can search for them later (e.g. in App Insights).
        logger.LogInformation(
            "Created quote {QuoteId} for user {UserId}", quote.Id, quote.OwnerId);

        return quote;
    }

    public async Task UpdateAsync(Quote quote, CancellationToken ct)
    {
        // The quote came from an AsNoTracking query, so EF doesn't know it. Update() attaches
        // it and marks every column as changed; SaveChanges then writes the whole row.
        db.Quotes.Update(quote);
        await db.SaveChangesAsync(ct);
    }

    // Hard delete (the row is gone for good). Not used by any endpoint today.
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
