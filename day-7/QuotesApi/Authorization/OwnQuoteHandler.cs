using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization;

// Checks that the authenticated user (sub claim) owns the quote they're trying to delete.
// The quoteId comes from the route value "id".
public sealed class OwnQuoteHandler(IQuoteRepository repo)
    : AuthorizationHandler<OwnQuoteRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OwnQuoteRequirement requirement)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(sub))
            return; // no sub claim → fail (don't call Succeed)

        if (context.Resource is not HttpContext httpContext)
            return;

        if (!int.TryParse(
                httpContext.GetRouteValue("id")?.ToString(), out var quoteId))
            return;

        var quote = await repo.GetByIdAsync(quoteId, CancellationToken.None);
        // Not found → fail (no Succeed) → 403, NOT 404: the endpoint never runs.
        // Deliberate: doesn't reveal which ids exist, and succeeding here would let the
        // endpoint act on a quote created with this id after the ownership check.
        if (quote is null)
            return;

        if (quote.OwnerId == sub)
            context.Succeed(requirement);
    }
}
