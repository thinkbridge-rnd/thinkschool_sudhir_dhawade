using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization;

// Every early return denies access (fail closed) -> 403.
public sealed class OwnQuoteHandler(IQuoteRepository repo)
    : AuthorizationHandler<OwnQuoteRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OwnQuoteRequirement requirement)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(sub))
            return;

        if (context.Resource is not HttpContext httpContext)
            return;

        if (!int.TryParse(
                httpContext.GetRouteValue("id")?.ToString(), out var quoteId))
            return;

        // The authorization API gives us no request token here.
        var quote = await repo.GetByIdAsync(quoteId, CancellationToken.None);

        // Missing quote -> 403, not 404, so strangers can't probe which ids exist.
        if (quote is null)
            return;

        if (quote.OwnerId == sub)
            context.Succeed(requirement);
    }
}
