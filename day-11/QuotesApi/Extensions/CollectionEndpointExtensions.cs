using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

// HTTP endpoints for collections (a named list of up to 50 quotes, like a playlist):
//   POST   /api/collections                                - create a collection
//   GET    /api/collections/{id}?ownerId=...               - read a collection
//   POST   /api/collections/{id}/items?ownerId=...         - add a quote to it
//   DELETE /api/collections/{id}/items/{quoteId}?ownerId=... - remove a quote from it
//
// The business rules (name length, max 50 items, no duplicates) live in the Collection
// class itself. When a rule is broken it throws CollectionRuleViolationException, and
// GlobalExceptionHandler turns that into a 400 response. So these endpoints don't repeat
// those checks.
//
// SECURITY NOTE: the owner is taken from the request (body or ?ownerId=) instead of from
// the caller's token. That means any logged-in user can create or change collections for
// any ownerId, and GET has no authorization at all, so anyone can read any collection
// if they know its id and ownerId. Quotes do this correctly by reading the token's "sub"
// claim (see EndpointExtensions.cs).
public static class CollectionEndpointExtensions
{
    public static WebApplication MapCollectionEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/collections");

        // POST /api/collections   body: { "name": "...", "ownerId": "..." }
        // Requires any valid token (no specific policy).
        group.MapPost("/", async (
            CreateCollectionRequest? request,
            ICollectionRepository repo,
            CancellationToken ct) =>
        {
            // A missing body also ends up here: request?.OwnerId is then null -> 400.
            var errors = ValidateOwnerId(request?.OwnerId);

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            // The constructor checks the name (3-80 characters). If it is invalid it throws,
            // and the client gets a 400 Problem Details from GlobalExceptionHandler.
            var collection = new Collection(request!.Name ?? string.Empty, request.OwnerId!);
            var created = await repo.AddAsync(collection, ct);

            // 201 + Location header. ownerId is URL-encoded because it could contain
            // characters such as '&' or spaces.
            return Results.Created(
                $"/api/collections/{created.Id}?ownerId={Uri.EscapeDataString(created.OwnerId)}",
                created);
        }).RequireAuthorization();

        // GET /api/collections/{id}?ownerId=...
        // Returns 404 both when the id doesn't exist and when it belongs to a different
        // owner, so the response doesn't reveal which ids exist.
        // No .RequireAuthorization() here: this endpoint is public.
        group.MapGet("/{id:int}", async (
            int id,
            string? ownerId,
            ICollectionRepository repo,
            CancellationToken ct) =>
        {
            var errors = ValidateOwnerId(ownerId);

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var collection = await repo.GetByIdAsync(id, ownerId!.Trim(), ct);

            return collection is null
                ? Results.NotFound()
                : Results.Ok(collection);
        });

        // POST /api/collections/{id}/items?ownerId=...   body: { "quoteId": 7 }
        // Adds an existing quote to the collection.
        group.MapPost("/{id:int}/items", async (
            int id,
            string? ownerId,
            AddCollectionItemRequest? request,
            ICollectionRepository collectionRepo,
            IQuoteRepository quoteRepo,
            IClock clock,
            CancellationToken ct) =>
        {
            var errors = ValidateOwnerId(ownerId);

            if (request is null)
                errors["body"] = ["A request body is required."];

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            // The collection is loaded WITH change tracking, so EF Core notices the new item
            // and saves it in UpdateAsync below.
            var collection = await collectionRepo.GetByIdAsync(
                id,
                ownerId!.Trim(),
                ct);

            if (collection is null)
                return Results.NotFound();

            // You can only add a quote that actually exists.
            if (await quoteRepo.GetByIdAsync(request!.QuoteId, ct) is null)
                return Results.NotFound();

            // Every change goes through the Collection class (the "aggregate root"), so its
            // rules are always applied. It throws (-> 400) on a duplicate or the 51st item.
            collection.AddItem(request.QuoteId, clock.UtcNow);
            await collectionRepo.UpdateAsync(collection, ct);

            return Results.Ok(collection);
        }).RequireAuthorization();

        // DELETE /api/collections/{id}/items/{quoteId}?ownerId=...
        // Removes a quote from the collection (the quote itself is not deleted).
        group.MapDelete("/{id:int}/items/{quoteId:int}", async (
            int id,
            int quoteId,
            string? ownerId,
            ICollectionRepository repo,
            CancellationToken ct) =>
        {
            var errors = ValidateOwnerId(ownerId);

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var collection = await repo.GetByIdAsync(id, ownerId!.Trim(), ct);

            if (collection is null)
                return Results.NotFound();

            // Throws (-> 400) if the quote isn't in this collection.
            collection.RemoveItem(quoteId);
            await repo.UpdateAsync(collection, ct);

            return Results.Ok(collection);
        }).RequireAuthorization();

        return app;
    }

    // Shared input check for ownerId: required, at most 100 characters (the size of the
    // OwnerId column in the database). Returns an empty dictionary when everything is fine.
    private static Dictionary<string, string[]> ValidateOwnerId(string? ownerId)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(ownerId))
            errors["ownerId"] = ["OwnerId is required."];
        else if (ownerId.Trim().Length > 100)
            errors["ownerId"] = ["OwnerId cannot exceed 100 characters."];

        return errors;
    }
}
