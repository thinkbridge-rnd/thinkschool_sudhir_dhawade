using MediatR;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes;

// Read model: only the fields the quote list screen shows.
public record QuoteListItem(int Id, string Text, string Author, DateTimeOffset CreatedAt);

public record QuotesPage(int Page, int Size, int TotalCount, List<QuoteListItem> Items);

// Query: asks a question, changes nothing.
public record GetQuotesQuery(int Page, int Size) : IRequest<QuotesPage>;

// Reads straight from the DbContext. No Quote entity is built and nothing is tracked.
public class GetQuotesHandler(AppDbContext db) : IRequestHandler<GetQuotesQuery, QuotesPage>
{
    public async Task<QuotesPage> Handle(GetQuotesQuery query, CancellationToken ct)
    {
        var total = await db.Quotes.CountAsync(ct);

        // A fixed order is required for paging, or pages can overlap or skip rows.
        var items = await db.Quotes
            .AsNoTracking()
            .OrderBy(q => q.Id)
            .Skip((query.Page - 1) * query.Size)
            .Take(query.Size)
            .Select(q => new QuoteListItem(q.Id, q.Text, q.Author, q.CreatedAt))
            .ToListAsync(ct);

        return new QuotesPage(query.Page, query.Size, total, items);
    }
}