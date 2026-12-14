using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using QuotesApi.Authorization;
using QuotesApi.Repositories;

namespace Quotes.Tests.Unit;

// The handler must fail CLOSED: whenever it cannot establish ownership it must not
// call Succeed, and must not throw (a throw becomes a 500 instead of a 403).
public class OwnQuoteHandlerTests
{
    private static readonly ClaimsPrincipal UserOne =
        new(new ClaimsIdentity([new Claim("sub", "1")], "test"));

    private static async Task<(AuthorizationHandlerContext Context, IQuoteRepository Repo)> Handle(object? resource)
    {
        var repo = Substitute.For<IQuoteRepository>();
        var context = new AuthorizationHandlerContext([new OwnQuoteRequirement()], UserOne, resource);

        await new OwnQuoteHandler(repo).HandleAsync(context);

        return (context, repo);
    }

    [Fact]
    public async Task HandleAsync_ResourceIsNotHttpContext_DoesNotSucceedOrQueryRepository()
    {
        // Arrange + Act: e.g. IAuthorizationService.AuthorizeAsync(user, someQuote, policy)
        var (context, repo) = await Handle(resource: new object());

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await repo.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Theory]
    [InlineData(null)]   // policy applied to a route without {id}
    [InlineData("abc")]  // policy applied to a route without the :int constraint
    public async Task HandleAsync_RouteIdMissingOrNotInteger_DoesNotSucceedOrQueryRepository(string? routeId)
    {
        // Arrange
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
