using System.Net;
using FluentAssertions;

namespace Tests.Domain;

// GET /health is the liveness probe. The container platform (Azure Container Apps) calls
// it repeatedly, and if it stops answering 200 the platform restarts the container.
// It must work WITHOUT a token, because the platform has no login.
// IClassFixture<CustomWebApplicationFactory> means xUnit creates one in-memory copy of
// the app for this class and passes it to the constructor.
public sealed class HealthCheckTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public HealthCheckTests(CustomWebApplicationFactory factory) =>
        _client = factory.CreateClient();

    // Without this test, putting auth on every endpoint (or removing MapHealthChecks)
    // would make the probe fail, and production would keep restarting healthy containers.
    // We call /health with no Authorization header and expect 200 with the body "Healthy".
    [Fact]
    public async Task Health_ReturnsOk_WithHealthyBody_WithoutAuth()
    {
        var response = await _client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }
}
