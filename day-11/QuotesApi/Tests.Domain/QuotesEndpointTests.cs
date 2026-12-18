using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace Tests.Domain;

// Integration tests for GET /api/quotes. They send real HTTP requests to the app, which
// runs in memory through CustomWebApplicationFactory, so routing, validation and JSON
// shape are all tested together.
public class QuotesEndpointTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    // Clients (front-ends) depend on the paged response shape: page, size, totalCount,
    // items. If someone renamed a field or returned a bare array, the clients would break.
    // We read the JSON and check that each field exists with the expected type and value.
    // (totalCount >= 0 only proves the field exists and is a number.)
    [Fact]
    public async Task GET_quotes_returns_paged_envelope()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes?page=1&size=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        root.GetProperty("page").GetInt32().Should().Be(1);
        root.GetProperty("size").GetInt32().Should().Be(10);
        root.GetProperty("totalCount").GetInt32().Should().BeGreaterThanOrEqualTo(0);
        root.GetProperty("items").ValueKind.Should().Be(JsonValueKind.Array);
    }

    // Without the size limit (1-100), a caller could ask for size=0 or size=1000000 and
    // overload the database. The endpoint must reply 400 with a clear message for the
    // "size" field (a validation problem response), not 500 and not an empty list.
    [Fact]
    public async Task GET_quotes_with_size_out_of_range_returns_400()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes?size=0");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // The body looks like { "errors": { "size": ["Size must be between 1 and 100."] } }.
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        root.GetProperty("errors").GetProperty("size").EnumerateArray()
            .Select(e => e.GetString())
            .Should().ContainSingle().Which.Should().Be("Size must be between 1 and 100.");
    }
}
