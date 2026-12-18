using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

// Tests for the app's global exception handler (Extensions/GlobalExceptionHandler.cs).
// It is the safety net for exceptions no endpoint caught. It must:
// - turn a broken business rule into a helpful 400 for the client, and
// - turn any unexpected crash into a plain 500 that never leaks internal details
//   (connection strings, passwords, stack traces) to the caller.
// Both answers use the standard "Problem Details" JSON format (application/problem+json).
public class GlobalExceptionHandlerTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // The collection endpoints rely on the global handler to turn domain rule
    // violations into 400s; they have no try/catch of their own. A 2-character name breaks
    // the "3 to 80 characters" rule, so the client must get a 400 that explains the rule,
    // not a 500.
    [Fact]
    public async Task PostCollection_NameViolatesDomainRule_Returns400ProblemWithRuleMessage()
    {
        // Arrange
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory);

        // Act
        var response = await client.PostAsync("/api/collections",
            Helpers.Json(new { name = "ab", ownerId = "user-1" }));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        problem.GetProperty("title").GetString().Should().Be("Invalid collection operation");
        problem.GetProperty("detail").GetString().Should().Contain("between 3 and 80 characters");
    }

    // An unexpected crash deep in the app must become a generic 500. The exception message
    // here contains fake secrets on purpose; the test proves none of it reaches the client.
    // Without this, an attacker could read server names and passwords from error responses.
    [Fact]
    public async Task GetQuotes_UnexpectedException_Returns500ProblemWithoutLeakingDetails()
    {
        // Arrange: a fake repository (TestDoubles.cs) that throws. ConfigureTestServices runs
        // after the app's own registrations, so it replaces the real repository.
        var throwingRepo = new StubQuoteRepository(_ =>
            throw new InvalidOperationException("secret db detail: Server=prod-sql;Password=hunter2"));
        await using var app = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddScoped<IQuoteRepository>(_ => throwingRepo)));
        var client = app.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await response.Content.ReadAsStringAsync();
        JsonDocument.Parse(body).RootElement.GetProperty("title").GetString()
            .Should().Be("Internal Server Error");
        body.Should().NotContain("secret db detail").And.NotContain("hunter2");
    }
}
