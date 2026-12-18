using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using QuotesApi.Authorization;
using QuotesApi.Repositories;

namespace Quotes.Tests.Unit;

// Unit tests for OwnQuoteHandler, the code behind the "can-delete-own-quote" policy
// ("you may only delete your own quote").
// The handler must fail CLOSED: whenever it cannot establish ownership it must not
// call Succeed, and must not throw (a throw becomes a 500 instead of a 403).
// These tests cover the early exits that happen before the database lookup.
// The "different owner" case is covered by AuthorizationPolicyTests in Tests.Domain.
public class OwnQuoteHandlerTests
{
    // A logged-in user with sub = "1". The "test" argument is the authentication type;
    // any non-empty value marks the identity as authenticated.
    private static readonly ClaimsPrincipal UserOne =
        new(new ClaimsIdentity([new Claim("sub", "1")], "test"));

    // Runs the handler the way ASP.NET Core would, without a web server.
    // AuthorizationHandlerContext is the object ASP.NET Core gives every handler: the
    // requirements to check, the user, and the "resource" (for endpoint policies this is
    // the HttpContext). After HandleAsync, context.HasSucceeded tells us the decision.
    // The repository is an NSubstitute fake, so we can check whether it was called.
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
        // Arrange + Act: e.g. IAuthorizationService.AuthorizeAsync(user, someQuote, policy)
        var (context, repo) = await Handle(resource: new object());

        // Assert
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
        // Arrange: a fake HTTP request with (or without) a route value "id".
        var http = new DefaultHttpContext();
        if (routeId is not null)
            http.Request.RouteValues["id"] = routeId;

        // Act
        var (context, repo) = await Handle(resource: http);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await repo.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }
}
