using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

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

        return app;
    }
}