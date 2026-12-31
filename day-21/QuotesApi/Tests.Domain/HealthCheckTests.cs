using System.Net;
using FluentAssertions;

namespace Tests.Domain;

// Liveness probe: Container Apps restarts the container if it stops answering 200.
// It must work WITHOUT a token, because the platform has no login.
public sealed class HealthCheckTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public HealthCheckTests(CustomWebApplicationFactory factory) =>
        _client = factory.CreateClient();

    // Without this test, putting auth on every endpoint (or removing MapHealthChecks)
    // would make the probe fail, and production would keep restarting healthy containers.
    [Fact]
    public async Task Health_ReturnsOk_WithHealthyBody_WithoutAuth()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
