using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace Tests.Domain;

public class QuotesEndpointTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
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

    [Fact]
    public async Task GET_quotes_with_size_out_of_range_returns_400()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes?size=0");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        root.GetProperty("errors").GetProperty("size").EnumerateArray()
            .Select(e => e.GetString())
            .Should().ContainSingle().Which.Should().Be("Size must be between 1 and 100.");
    }
}
