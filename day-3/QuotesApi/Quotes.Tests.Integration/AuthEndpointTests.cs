using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace Quotes.Tests.Integration;

public class AuthEndpointTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // --- POST /api/auth/login ---

    [Fact]
    public async Task Login_with_valid_credentials_returns_200_and_tokens()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("accessToken");
        body.Should().Contain("refreshToken");
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "wrong" }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "nobody@quotes.dev", password = "Passw0rd!" }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_with_missing_body_returns_400()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // --- POST /api/auth/refresh ---

    [Fact]
    public async Task Refresh_with_valid_token_returns_200_and_new_tokens()
    {
        var client = factory.CreateClient();

        var loginResp = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        var refreshToken = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshToken").GetString()!;

        var response = await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("accessToken");
    }

    [Fact]
    public async Task Refresh_with_garbage_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken = "not-a-real-token" }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // --- POST /api/auth/logout ---

    [Fact]
    public async Task Logout_with_valid_token_returns_204()
    {
        var client = factory.CreateClient();

        var loginResp = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        var refreshToken = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshToken").GetString()!;

        var response = await client.PostAsync("/api/auth/logout",
            Helpers.Json(new { refreshToken }));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Refresh_after_logout_returns_401()
    {
        var client = factory.CreateClient();

        var loginResp = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        var refreshToken = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshToken").GetString()!;

        await client.PostAsync("/api/auth/logout",
            Helpers.Json(new { refreshToken }));

        var response = await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
