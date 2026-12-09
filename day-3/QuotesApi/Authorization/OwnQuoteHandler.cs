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
        if (quote is null)
            return; // not found → let the endpoint return 404 normally

        if (quote.OwnerId == sub)
            context.Succeed(requirement);
    }
}
