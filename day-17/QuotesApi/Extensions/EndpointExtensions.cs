using System.Security.Claims;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;
using MediatR;
using QuotesApi.Features.Quotes;

namespace QuotesApi.Extensions;

public static class EndpointExtensions
{
    public static WebApplication MapQuoteEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/api/quotes");

        group.MapGet("/", async (
            int? page,
            int? size,
            ISender sender,
            CancellationToken ct) =>
        {
            int p = page ?? 1;
            int s = size ?? 10;

            var errors = new Dictionary<string, string[]>();

            if (p < 1)
                errors["page"] = ["Page must be greater than zero."];

            // Upper limit so a client can't ask for millions of rows at once.
            if (s < 1 || s > 100)
                errors["size"] = ["Size must be between 1 and 100."];

            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var result = await sender.Send(new GetQuotesQuery(p, s), ct);

            return Results.Ok(new
            {
                page = p,
                size = s,
                totalCount = result.TotalCount,
                items = result.Items
            });
        }).RequireAuthorization("can-read-quotes");

        group.MapPost("/", async (
            ClaimsPrincipal user,
            CreateQuoteRequest? request,
            ISender sender,
            IClock clock,
            CancellationToken ct) =>
        {
            if (request is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["body"] = ["Request body is required."]
                });

            // Owner comes from the token's "sub" claim, never the body, so nobody can post as
            // someone else.
            var ownerId = user.FindFirstValue("sub") ?? string.Empty;

            var result = await sender.Send(new CreateQuoteCommand(request.Author ?? String.Empty,
                                                                  request.Text ?? String.Empty,
                                                                  ownerId
                                                            ), ct);

            if (!result.IsSuccess)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["quote"] = [result.Error!]
                });

            var created = result.Value!;

            return Results.Created($"/api/quotes/{created.Id}", created);
        }).RequireAuthorization("can-edit-quotes");

        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            CancellationToken ct) =>
        {
            var quote = await repo.GetByIdAsync(id, ct);

            return quote is null
                ? Results.NotFound()
                : Results.Ok(quote);
        }).RequireAuthorization("can-read-quotes");

        // Soft delete. OwnQuoteHandler runs first: not the owner or not found -> 403. Deleting
        // again also gives 403, because the query filter hides the deleted quote.
        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repo,
            ICollectionRepository collectionRepo,
            CancellationToken ct) =>
        {
            // 409: deleting would leave collections pointing at a missing quote.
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
