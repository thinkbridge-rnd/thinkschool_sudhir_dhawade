using Microsoft.AspNetCore.Authorization;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization;

// Enforces the "can-delete-own-quote" policy: you may only delete a quote YOU created.
//
// A simple claim check can't do this: the answer depends on data in the database (who owns
// quote 7?). So this handler loads the quote and compares its OwnerId with the caller's
// "sub" claim (user id). It runs BEFORE the DELETE endpoint code.
//
// How handlers work: calling context.Succeed(requirement) means "allowed". Simply
// returning without calling it means "not allowed" -> the caller gets 403 Forbidden.
// Every early "return" below therefore denies access ("fail closed").
public sealed class OwnQuoteHandler(IQuoteRepository repo)
    : AuthorizationHandler<OwnQuoteRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OwnQuoteRequirement requirement)
    {
        // Who is calling? No user id in the token -> deny.
        var sub = context.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(sub))
            return;

        // For endpoint authorization, Resource is the current HttpContext. We need it to
        // read the {id} from the URL.
        if (context.Resource is not HttpContext httpContext)
            return;

        // The quote id from the route, e.g. DELETE /api/quotes/7 -> 7.
        if (!int.TryParse(
                httpContext.GetRouteValue("id")?.ToString(), out var quoteId))
            return;

        // CancellationToken.None: the authorization API gives us no request token here.
        var quote = await repo.GetByIdAsync(quoteId, CancellationToken.None);

        // Quote doesn't exist -> deny (403, not 404), and the endpoint never runs.
        // On purpose: a 404 would tell a stranger which quote ids exist. Also, if we allowed
        // it, the endpoint could act on a quote created with this id after this check ran.
        if (quote is null)
            return;

        // The only path to "allowed": the caller is the owner.
        if (quote.OwnerId == sub)
            context.Succeed(requirement);
    }
}
