using System.Net;
using FluentAssertions;

namespace Tests.Domain;

// GET /health is the container liveness probe: anonymous, 200, body "Healthy".
public sealed class HealthCheckTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public HealthCheckTests(CustomWebApplicationFactory factory) =>
        _client = factory.CreateClient();

    [Fact]
    public async Task Health_ReturnsOk_WithHealthyBody_WithoutAuth()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
