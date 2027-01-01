using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes;

// Read model: only the fields the quote list screen shows.
public record QuoteListItem(int Id, string Text, string Author, DateTimeOffset CreatedAt);

public record QuotesPage(int Page, int Size, int TotalCount, List<QuoteListItem> Items);

// Query: asks a question, changes nothing.
public record GetQuotesQuery(int Page, int Size) : IRequest<QuotesPage>
{
    // On every cached page, so QuoteRepository can remove them all after a write.
    public const string CacheTag = "quotes";
}

// Cached. On a miss it reads straight from the DbContext: no Quote entity, nothing tracked.
public class GetQuotesHandler(
    HybridCache cache,
    IServiceScopeFactory scopeFactory,
    ILogger<GetQuotesHandler> logger) : IRequestHandler<GetQuotesQuery, QuotesPage>
{
    public async Task<QuotesPage> Handle(GetQuotesQuery query, CancellationToken ct) =>
        await cache.GetOrCreateAsync(
            $"quotes:page={query.Page}:size={query.Size}",
            async token => await LoadAsync(query, token),
            tags: [GetQuotesQuery.CacheTag],
            cancellationToken: ct);

    // Concurrent requests for the same page share one call. It gets its own scope, because the
    // first request's DbContext is disposed if that client disconnects while others still wait.
    // ct is HybridCache's token: cancelled only when every waiting request is cancelled.
    private async Task<QuotesPage> LoadAsync(GetQuotesQuery query, CancellationToken ct)
    {
        logger.LogInformation(
            "Cache miss: quotes page {Page} size {Size}", query.Page, query.Size);

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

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