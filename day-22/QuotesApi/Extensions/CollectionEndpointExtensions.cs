using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

// Business rules live in Collection; a broken rule throws and GlobalExceptionHandler
// answers 400, so the endpoints don't repeat those checks.
//
// SECURITY: ownerId comes from the request, not the token, so any logged-in user can change
// any owner's collections, and GET needs no token at all. Quotes use the "sub" claim instead.
public static class CollectionEndpointExtensions
{
    public static WebApplication MapCollectionEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/collections");

        group.MapPost("/", async (
            CreateCollectionRequest? request,
            ICollectionRepository repo,
            CancellationToken ct) =>
        {
            // A missing body also lands here: request?.OwnerId is null -> 400.
            var errors = ValidateOwnerId(request?.OwnerId);

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var collection = new Collection(request!.Name ?? string.Empty, request.OwnerId!);
            var created = await repo.AddAsync(collection, ct);

            return Results.Created(
                $"/api/collections/{created.Id}?ownerId={Uri.EscapeDataString(created.OwnerId)}",
                created);
        }).RequireAuthorization();

        // 404 also for another owner's collection, so it doesn't reveal which ids exist.
        // Public: no RequireAuthorization (see the SECURITY note above).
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

            // Tracked, so UpdateAsync saves the new item.
            var collection = await collectionRepo.GetByIdAsync(
                id,
                ownerId!.Trim(),
                ct);

            if (collection is null)
                return Results.NotFound();

            if (await quoteRepo.GetByIdAsync(request!.QuoteId, ct) is null)
                return Results.NotFound();

            // Every change goes through the aggregate, so its rules always apply.
            collection.AddItem(request.QuoteId, clock.UtcNow);
            await collectionRepo.UpdateAsync(collection, ct);

            return Results.Ok(collection);
        }).RequireAuthorization();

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

            collection.RemoveItem(quoteId);
            await repo.UpdateAsync(collection, ct);

            return Results.Ok(collection);
        }).RequireAuthorization();

        return app;
    }

    // 100 = size of the OwnerId column.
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
