using System.Security.Claims;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

// HTTP endpoints for quotes:
//   GET    /api/quotes?page=1&size=10  - list quotes, one page at a time   (anyone)
//   POST   /api/quotes                 - create a quote                    (needs scope quotes.write)
//   GET    /api/quotes/{id}            - get one quote                     (anyone)
//   DELETE /api/quotes/{id}            - soft-delete a quote               (only its owner)
//
// Pattern used in every endpoint: check the input, return 400 with a clear message if it is
// wrong, then call the repository, then map the outcome to an HTTP status code.
public static class EndpointExtensions
{
    public static WebApplication MapQuoteEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/quotes");

        // GET /api/quotes?page=1&size=10
        // Paging: return only one "page" of results instead of the whole table, so the
        // response stays small and fast no matter how many quotes exist.
        group.MapGet("/", async (
            int? page,
            int? size,
            IQuoteRepository repo,
            CancellationToken ct) =>
        {
            // Defaults when the query string leaves them out.
            int p = page ?? 1;
            int s = size ?? 10;

            // Collect all problems first, so the client sees every error in one response.
            var errors = new Dictionary<string, string[]>();

            if (p < 1)
                errors["page"] = ["Page must be greater than zero."];

            // Upper limit stops a client from asking for millions of rows at once.
            if (s < 1 || s > 100)
                errors["size"] = ["Size must be between 1 and 100."];

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var result = await repo.GetPagedAsync(p, s, ct);

            // totalCount lets the client work out how many pages there are.
            return Results.Ok(new
            {
                page = p,
                size = s,
                totalCount = result.TotalCount,
                items = result.Items
            });
        });

        // POST /api/quotes
        // Creates a quote owned by the logged-in user. Requires the "can-edit-quotes" policy
        // (permission quotes.write, in a "scope" claim for our tokens or an "scp" claim for
        // Entra tokens): 401 without a token, 403 without the permission.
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

            // The owner is taken from the token's "sub" (subject = user id) claim, never from
            // the request body, so nobody can create a quote in someone else's name.
            var ownerId = user.FindFirstValue("sub") ?? string.Empty;

            // Quote.Create applies the business rules (author/text length, owner present)
            // and returns either a valid Quote or an error message.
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

            // 201 Created + a Location header pointing at the new quote's URL.
            return Results.Created($"/api/quotes/{created.Id}", created);
        }).RequireAuthorization("can-edit-quotes");

        // GET /api/quotes/{id}
        // ":int" in the route means only numbers match; /api/quotes/abc gives 404.
        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            CancellationToken ct) =>
        {
            var quote = await repo.GetByIdAsync(id, ct);

            return quote is null
                ? Results.NotFound()
                : Results.Ok(quote);
        });

        // DELETE /api/quotes/{id}
        // "Soft delete": the row is NOT removed. It is only marked IsDeleted = true, so the
        // data can still be recovered or audited later.
        // The "can-delete-own-quote" policy (OwnQuoteHandler) runs BEFORE this code: if the
        // caller doesn't own the quote, or it doesn't exist, they get 403 and we never get here.
        // After this, the global query filter in AppDbContext hides the quote everywhere:
        // GET returns 404, it disappears from the list, and deleting it again gives 403
        // (to OwnQuoteHandler it simply no longer exists).
        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            ICollectionRepository collectionRepo,
            CancellationToken ct) =>
        {
            // A quote that is part of a collection can't be deleted; otherwise collections
            // would point at a quote that is gone. 409 Conflict = "not allowed in the
            // current state".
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

            // 204 No Content = success, nothing to send back.
            return Results.NoContent();
        }).RequireAuthorization("can-delete-own-quote");

        return app;
    }
}
