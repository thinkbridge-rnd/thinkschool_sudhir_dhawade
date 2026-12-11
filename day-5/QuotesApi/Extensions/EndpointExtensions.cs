using System.Security.Claims;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class EndpointExtensions
{
    public static WebApplication MapQuoteEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/quotes");

        // GET: /api/quotes?page=1&size=10
        group.MapGet("/", async (
            int? page,
            int? size,
            IQuoteRepository repo,
            CancellationToken ct) =>
        {
            int p = page ?? 1;
            int s = size ?? 10;

            var errors = new Dictionary<string, string[]>();

            if (p < 1)
                errors["page"] = ["Page must be greater than zero."];

            if (s < 1 || s > 100)
                errors["size"] = ["Size must be between 1 and 100."];

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var result = await repo.GetPagedAsync(p, s, ct);

            return Results.Ok(new
            {
                page = p,
                size = s,
                totalCount = result.TotalCount,
                items = result.Items
            });
        });

        // POST: /api/quotes — requires scope = quotes.write
        group.MapPost("/", async (
            ClaimsPrincipal user,
            CreateQuoteRequest? request,
            IQuoteRepository repo,
            IClock clock,
            CancellationToken ct) =>
        {
            if (request is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["body"] = ["Request body is required."]
                });

            var ownerId = user.FindFirstValue("sub") ?? string.Empty;

            var result = Quote.Create(
                request.Author ?? string.Empty,
                request.Text ?? string.Empty,
                clock.UtcNow,
                ownerId);

            if (!result.IsSuccess)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["quote"] = [result.Error!]
                });

            var created = await repo.AddAsync(result.Value!, ct);

            return Results.Created($"/api/quotes/{created.Id}", created);
        }).RequireAuthorization("can-edit-quotes");

        // GET: /api/quotes/{id}
        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            CancellationToken ct) =>
        {
            Thread.Sleep(1500); // Deliberately slow for Day 5 Task 01 — removed in next commit

            var quote = await repo.GetByIdAsync(id, ct);

            return quote is null
                ? Results.NotFound()
                : Results.Ok(quote);
        });

        // DELETE: /api/quotes/{id}
        // Soft-delete: marks IsDeleted = true, record stays in the database.
        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            ICollectionRepository collectionRepo,
            CancellationToken ct) =>
        {
            if (await collectionRepo.IsQuoteInUseAsync(id, ct))
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Quote is in use",
                    detail: "Remove the quote from its collections before deleting it.");

            var quote = await repo.GetByIdAsync(id, ct);
            if (quote is null)
                return Results.NotFound();

            quote.SoftDelete();
            await repo.UpdateAsync(quote, ct);

            return Results.NoContent();
        }).RequireAuthorization("can-delete-own-quote");

        return app;
    }
}
