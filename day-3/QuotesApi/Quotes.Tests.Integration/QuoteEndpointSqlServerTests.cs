using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// Same endpoint coverage as QuoteEndpointTests but backed by a real SQL Server container.
// IAsyncLifetime on SqlServerFactory starts/stops the container around the class.
public class QuoteEndpointSqlServerTests(SqlServerFactory factory)
    : IClassFixture<SqlServerFactory>
{
    // --- GET /api/quotes ---

    [Fact]
    public async Task GET_quotes_returns_200_and_items_array()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("items");
    }

    // --- POST /api/quotes ---

    [Fact]
    public async Task POST_quotes_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task POST_quotes_with_valid_token_returns_201_and_location_header()
    {
        var client = factory.CreateClient();
        SqlServerHelpers.Authorize(client, factory);

        var response = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
    }

    [Fact]
    public async Task POST_quotes_with_blank_author_returns_400_problem_details()
    {
        var client = factory.CreateClient();
        SqlServerHelpers.Authorize(client, factory);

        var response = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "", text = "Some text." }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Author must be between");
    }

    // --- DELETE /api/quotes/{id} ---

    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/quotes/9999");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DELETE_own_quote_returns_204()
    {
        var client = factory.CreateClient();
        SqlServerHelpers.Authorize(client, factory, userId: 1);

        var createResp = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "Marcus", text = "The obstacle is the way." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var id = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();

        var deleteResp = await client.DeleteAsync($"/api/quotes/{id}");

        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
