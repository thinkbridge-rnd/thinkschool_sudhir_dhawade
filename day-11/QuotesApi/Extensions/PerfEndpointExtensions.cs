using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

namespace QuotesApi.Extensions;

// Development only. Deliberately slow endpoints for the profiling exercise.
public static class PerfEndpointExtensions
{
    public static WebApplication MapPerfEndpoints(this WebApplication app)
    {
        // Slow on purpose: N+1 (one query per author) and no index on Author.
        app.MapGet("/perf/authors-slow", async (AppDbContext db, CancellationToken ct) =>
        {
            var authors = await db.Quotes
                //.AsNoTracking()
                .Select(q => q.Author)
                .Distinct()
                .ToListAsync(ct);

            var result = new List<object>();
            foreach (var author in authors)
            {
                var quotes = await db.Quotes
                    //.AsNoTracking()
                    .Where(q => q.Author == author)
                    .ToListAsync(ct);

                result.Add(new { author, count = quotes.Count });
            }

            return Results.Ok(result);
        });

        return app;
    }
}