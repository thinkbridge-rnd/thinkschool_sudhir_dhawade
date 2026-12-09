using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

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
            var errors = ValidateOwnerId(request?.OwnerId);

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            // The aggregate validates the name (3-80 chars) and throws -> 400 ProblemDetails.
            var collection = new Collection(request!.Name ?? string.Empty, request.OwnerId!);
            var created = await repo.AddAsync(collection, ct);

            return Results.Created(
                $"/api/collections/{created.Id}?ownerId={Uri.EscapeDataString(created.OwnerId)}",
                created);
        }).RequireAuthorization();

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

            var collection = await collectionRepo.GetByIdAsync(
                id,
                ownerId!.Trim(),
                ct);

            if (collection is null)
                return Results.NotFound();

            if (await quoteRepo.GetByIdAsync(request!.QuoteId, ct) is null)
                return Results.NotFound();

            // All mutation goes through the aggregate root; it throws if an invariant breaks.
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
