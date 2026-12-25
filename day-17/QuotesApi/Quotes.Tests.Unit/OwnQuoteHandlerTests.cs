using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using QuotesApi.Authorization;
using QuotesApi.Repositories;

namespace Quotes.Tests.Unit;

// Fail closed: when ownership can't be established, no Succeed and no throw (a throw is a 500).
// The "different owner" case is covered by Tests.Domain/AuthorizationPolicyTests.
public class OwnQuoteHandlerTests
{
    // Any non-empty authentication type marks the identity as authenticated.
    private static readonly ClaimsPrincipal UserOne =
        new(new ClaimsIdentity([new Claim("sub", "1")], "test"));

    // Runs the handler as ASP.NET Core would. The repository is an NSubstitute fake, so tests
    // can check whether it was called.
    private static async Task<(AuthorizationHandlerContext Context, IQuoteRepository Repo)> Handle(object? resource)
    {
        var repo = Substitute.For<IQuoteRepository>();
        var context = new AuthorizationHandlerContext([new OwnQuoteRequirement()], UserOne, resource);

        await new OwnQuoteHandler(repo).HandleAsync(context);

        return (context, repo);
    }

    // The policy might be used from code instead of an endpoint, and then the resource is
    // not an HttpContext, so there is no route id to read. The handler must deny it,
    // not crash, and must not touch the database.
    [Fact]
    public async Task HandleAsync_ResourceIsNotHttpContext_DoesNotSucceedOrQueryRepository()
    {
        // e.g. IAuthorizationService.AuthorizeAsync(user, someQuote, policy)
        var (context, repo) = await Handle(resource: new object());

        context.HasSucceeded.Should().BeFalse();
        await repo.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    // If the policy is put on a route with no {id}, or an {id} that isn't a number,
    // the handler can't know which quote is meant. It must deny the request (403) and
    // must not throw a parse error (500).
    [Theory]
    [InlineData(null)]   // policy applied to a route without {id}
    [InlineData("abc")]  // policy applied to a route without the :int constraint
    public async Task HandleAsync_RouteIdMissingOrNotInteger_DoesNotSucceedOrQueryRepository(string? routeId)
    {
        // A fake HTTP request with (or without) a route value "id".
        var http = new DefaultHttpContext();
        if (routeId is not null)
            http.Request.RouteValues["id"] = routeId;

        var (context, repo) = await Handle(resource: http);

        context.HasSucceeded.Should().BeFalse();
        await repo.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }
}
