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

// The app seeds test@quotes.dev / Passw0rd! at startup. The class shares one factory and
// database, so each test logs in itself.
public class AuthEndpointTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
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

    // An unknown email gets the same 401 as a wrong password, so an attacker cannot
    // use the login endpoint to find out which emails have accounts.
    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "nobody@quotes.dev", password = "Passw0rd!" }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // A body with no email or password is a broken client, not a failed login:
    // validation must answer 400 Bad Request before any password check runs.
    [Fact]
    public async Task Login_with_missing_body_returns_400()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // Clients stay logged in by trading the refresh token for new tokens.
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

    // Logout must really revoke the refresh token on the server. Otherwise a stolen token
    // keeps working after the user "logged out". Log in, log out, then try to refresh with
    // the same token: it must be refused with 401.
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

    // Without validation a blank token would become 401 (refresh) or 204 (logout), hiding the
    // client bug. The 400 body must name the field ("refreshToken").
    [Theory]
    [InlineData("/api/auth/refresh", "")]
    [InlineData("/api/auth/refresh", "   ")]
    [InlineData("/api/auth/logout", "")]
    [InlineData("/api/auth/logout", "   ")]
    public async Task RefreshOrLogout_BlankRefreshToken_Returns400WithRefreshTokenError(
        string path, string refreshToken)
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync(path, Helpers.Json(new { refreshToken }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("errors");
        errors.TryGetProperty("refreshToken", out _).Should().BeTrue();
    }

    // Clients use "expiresIn" (seconds) to decide when to refresh. If it were hardcoded
    // (e.g. 900) while the real token lifetime is configured differently, clients would
    // refresh too late and get 401s. This checks expiresIn equals the token's own exp - iat,
    // on both login and refresh.
    [Fact]
    public async Task LoginAndRefresh_NonDefaultAccessLifetime_ExpiresInMatchesTokenExpMinusIat()
    {
        // A non-default lifetime, so a hardcoded 900 cannot pass. Separate factory, so the shared
        // class fixture is not changed for other tests.
        using var baseFactory = new IntegrationFactory();
        await using var shortLived = baseFactory.WithWebHostBuilder(b =>
            b.UseSetting("Jwt:AccessTokenLifetime", "00:05:00"));
        var client = shortLived.CreateClient();

        var login = await ReadTokenResponse(await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" })));
        var refreshed = await ReadTokenResponse(await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken = login.RefreshToken })));

        // Assert: decode each access token and compare its real lifetime (exp - iat)
        // with expiresIn. Both must be 300 seconds (5 minutes).
        foreach (var token in new[] { login, refreshed })
        {
            var jwt = new JsonWebToken(token.AccessToken);
            var lifetime = (int)(jwt.ValidTo - jwt.IssuedAt).TotalSeconds;
            token.ExpiresIn.Should().Be(lifetime).And.Be(300);
        }
    }

    // The refresh token lifetime must come from configuration (RefreshToken:Lifetime), both in
    // the response (refreshExpiresInDays) and in the expiry date stored in the database.
    // Otherwise changing the setting would have no effect, or the client would be told a
    // different lifetime than the server enforces.
    [Fact]
    public async Task Login_ConfiguredRefreshLifetime_StoredTokenExpiresAtNowPlusLifetime()
    {
        // Non-default lifetime, and a frozen clock so ExpiresAt can be compared exactly (the real
        // clock moves on during the test).
        var now = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);

        // ConfigureTestServices runs AFTER the app's own registrations, so this
        // AddSingleton(clock) wins over the app's real SystemClock.
        using var baseFactory = new IntegrationFactory();
        await using var app = baseFactory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RefreshToken:Lifetime", "2.00:00:00");
            b.ConfigureTestServices(s => s.AddSingleton(clock));
        });
        var client = app.CreateClient();

        var response = await client.PostAsync("/api/auth/login",
            Helpers.Json(new { email = "test@quotes.dev", password = "Passw0rd!" }));

        // Assert: the response tells the client 2 days...
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await response.Content.ReadAsStringAsync())
            .RootElement.GetProperty("refreshExpiresInDays").GetInt32().Should().Be(2);

        // ...and the row saved in the database really expires 2 days after "now".
        // This factory has its own fresh database, so exactly one token row exists.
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
