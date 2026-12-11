using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

public class GlobalExceptionHandlerTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // The collection endpoints rely on the global handler to turn domain rule
    // violations into 400s — they have no try/catch of their own.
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

    [Fact]
    public async Task GetQuotes_UnexpectedException_Returns500ProblemWithoutLeakingDetails()
    {
        // Arrange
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
