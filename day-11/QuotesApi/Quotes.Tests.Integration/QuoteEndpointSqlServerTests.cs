using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace Quotes.Tests.Integration;

// A subset of QuoteEndpointTests, run against a real SQL Server container instead of
// SQLite (see SqlServerFactory.cs), because production uses SQL Server.
// It covers list, create (401 / 201 / 400), delete (401 / 204) and soft delete hiding the
// quote (404 + not listed). It does NOT repeat the
// 403 cases (missing scope, someone else's quote, nonexistent id); those run only on SQLite.
// [Collection("SqlServer")] shares one container instance across all SqlServer test classes
// (see SqlServerCollection.cs). Docker must be running for these tests.
[Collection("SqlServer")]
public class QuoteEndpointSqlServerTests(SqlServerFactory factory)
{
    // --- GET /api/quotes ---

    // Listing quotes is public (no token) and returns a JSON page with an "items" array.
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

    // Creating a quote needs a login. Without a token the answer must be 401.
    [Fact]
    public async Task POST_quotes_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // With a valid token the quote is saved in SQL Server: 201 Created plus a Location
    // header that points to the new quote.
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

    // Invalid input (blank author) must be rejected with 400 and a message that says
    // which rule failed, before anything reaches the database.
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

    // Deleting needs a login. Without a token the answer must be 401.
    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/quotes/9999");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // A user can delete their own quote. Arrange: create a quote as user 1 and read its id.
    // Act: delete it as the same user. Assert: 204 No Content.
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

    // Soft delete on real SQL Server: the global query filter ("WHERE IsDeleted = 0") must
    // hide a deleted quote from GET by id (404) and from the list. Run here as well as on
    // SQLite because the filter's SQL is generated differently for each database.
    [Fact]
    public async Task Deleted_quote_returns_404_and_is_not_listed()
    {
        var client = factory.CreateClient();
        SqlServerHelpers.Authorize(client, factory, userId: 1);

        var createResp = await client.PostAsync("/api/quotes",
            SqlServerHelpers.Json(new { author = "Epictetus", text = "It's not what happens to you." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();

        (await client.DeleteAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        var list = JsonDocument.Parse(await client.GetStringAsync("/api/quotes?size=100"));
        list.RootElement.GetProperty("items").EnumerateArray()
            .Select(q => q.GetProperty("id").GetInt32())
            .Should().NotContain(id);
    }
}
