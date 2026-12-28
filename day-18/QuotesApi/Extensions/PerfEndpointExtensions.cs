using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Features.Quotes;
using MediatR;

namespace QuotesApi.Extensions;

// Development only. Day 11 profiling endpoint: was N+1, now one GROUP BY (see PERF-NOTES.md).
public static class PerfEndpointExtensions
{
    public static WebApplication MapPerfEndpoints(this WebApplication app)
    {
        app.MapGet("/perf/authors-slow", async (AppDbContext db, CancellationToken ct) =>
        {
            var result = await db.Quotes.AsNoTracking()
                .GroupBy(q => q.Author)
                .Select(g => new { author = g.Key, count = g.Count() })
                .ToListAsync(ct);
            return Results.Ok(result);
        });

                // Day 12 comparison: the same list page (page 1, 20 items) through EF and through Dapper.
        app.MapGet("/perf/quotes-ef", async (ISender sender, CancellationToken ct) =>
            Results.Ok(await sender.Send(new GetQuotesQuery(1, 20), ct)));

        app.MapGet("/perf/quotes-dapper", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await new GetQuotesDapper(db).HandleAsync(1, 20, ct)));

        return app;
    }
}