using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using QuotesApi.Data;
using Microsoft.IdentityModel.JsonWebTokens;
using QuotesApi.Services;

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

    // --- Validation: refresh/logout without a token ---

    // Without this check an empty token silently becomes 401 (refresh) or 204 (logout),
    // hiding a broken client behind a "success" or an auth failure.
    [Theory]
    [InlineData("/api/auth/refresh", "")]
    [InlineData("/api/auth/refresh", "   ")]
    [InlineData("/api/auth/logout", "")]
    [InlineData("/api/auth/logout", "   ")]
    public async Task RefreshOrLogout_BlankRefreshToken_Returns400WithRefreshTokenError(
        string path, string refreshToken)
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsync(path, Helpers.Json(new { refreshToken }));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("errors");
        errors.TryGetProperty("refreshToken", out _).Should().BeTrue();
    }

    // --- expiresIn must describe the token actually issued ---

    [Fact]
    public async Task LoginAndRefresh_NonDefaultAccessLifetime_ExpiresInMatchesTokenExpMinusIat()
    {
        // Arrange: a lifetime other than the 15-minute default, so a hardcoded 900 cannot pass.
        // Set through configuration, the same path appsettings.json / Key Vault use.
        using var baseFactory = new IntegrationFactory();
        await using var shortLived = baseFactory.WithWebHostBuilder(b =>
            b.UseSetting("Jwt:AccessTokenLifetime", "00:05:00"));
        var client = shortLived.CreateClient();

        // Act
        var login = await ReadTokenResponse(await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" })));
        var refreshed = await ReadTokenResponse(await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken = login.RefreshToken })));

        // Assert
        foreach (var token in new[] { login, refreshed })
        {
            var jwt = new JsonWebToken(token.AccessToken);
            var lifetime = (int)(jwt.ValidTo - jwt.IssuedAt).TotalSeconds;
            token.ExpiresIn.Should().Be(lifetime).And.Be(300);
        }
    }

    // --- refresh token lifetime comes from RefreshToken:Lifetime ---

    [Fact]
    public async Task Login_ConfiguredRefreshLifetime_StoredTokenExpiresAtNowPlusLifetime()
    {
        // Arrange: a lifetime other than the 7-day default, and a frozen clock so
        // ExpiresAt can be compared exactly.
        var now = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        using var baseFactory = new IntegrationFactory();
        await using var app = baseFactory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RefreshToken:Lifetime", "2.00:00:00");
            b.ConfigureTestServices(s => s.AddSingleton(clock));
        });
        var client = app.CreateClient();

        // Act
        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshExpiresInDays").GetInt32().Should().Be(2);

        using var scope = app.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .RefreshTokens.AsNoTracking().SingleAsync();
        stored.ExpiresAt.Should().Be(now + TimeSpan.FromDays(2));
    }

    private static async Task<(string AccessToken, int ExpiresIn, string RefreshToken)> ReadTokenResponse(
        HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return (root.GetProperty("accessToken").GetString()!,
                root.GetProperty("expiresIn").GetInt32(),
                root.GetProperty("refreshToken").GetString()!);
    }
}
