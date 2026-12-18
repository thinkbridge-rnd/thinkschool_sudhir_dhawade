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

// End-to-end tests for the login / refresh / logout endpoints (/api/auth/*).
// Each test sends real HTTP requests to the real app running in memory
// (see IntegrationFactory.cs). The app seeds the user test@quotes.dev / Passw0rd! at startup.
//
// IClassFixture<IntegrationFactory>: xUnit creates ONE factory (one app + one database)
// for this whole class and passes it to the constructor. Tests in the class share it,
// so each test logs in itself and does not depend on what another test did.
public class AuthEndpointTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // --- POST /api/auth/login ---

    // The happy path: correct email and password must return 200 with both tokens.
    // If this broke, no user could log in.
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

    // A wrong password must be rejected with 401, never logged in.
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

    // --- POST /api/auth/refresh ---

    // Access tokens live only 15 minutes. A client keeps the user logged in by trading its
    // refresh token for new tokens. Arrange: log in to get a real refresh token.
    // Act: call refresh with it. Assert: 200 with a new access token.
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

    // A made-up refresh token must not get new tokens: 401.
    [Fact]
    public async Task Refresh_with_garbage_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/refresh",
            Helpers.Json(new { refreshToken = "not-a-real-token" }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // --- POST /api/auth/logout ---

    // Logout with a real refresh token succeeds with 204 No Content (nothing to return).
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

    // --- Validation: refresh/logout without a token ---

    // An empty or whitespace refresh token means the client is broken. Without validation it
    // would silently become 401 (refresh) or 204 (logout), hiding the bug behind an auth
    // failure or a fake "success". [Theory] + [InlineData] runs this test once per row.
    // The 400 body must name the bad field ("refreshToken") under "errors".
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

    // Clients use "expiresIn" (seconds) to decide when to refresh. If it were hardcoded
    // (e.g. 900) while the real token lifetime is configured differently, clients would
    // refresh too late and get 401s. This checks expiresIn equals the token's own exp - iat,
    // on both login and refresh.
    [Fact]
    public async Task LoginAndRefresh_NonDefaultAccessLifetime_ExpiresInMatchesTokenExpMinusIat()
    {
        // Arrange: a lifetime other than the 15-minute default, so a hardcoded 900 cannot pass.
        // Set through configuration, the same path appsettings.json uses in production.
        // WithWebHostBuilder makes a copy of the factory with extra settings; a separate
        // factory is used so the shared class fixture is not changed for other tests.
        using var baseFactory = new IntegrationFactory();
        await using var shortLived = baseFactory.WithWebHostBuilder(b =>
            b.UseSetting("Jwt:AccessTokenLifetime", "00:05:00"));
        var client = shortLived.CreateClient();

        // Act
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

    // --- refresh token lifetime comes from RefreshToken:Lifetime ---

    // The refresh token lifetime must come from configuration (RefreshToken:Lifetime), both in
    // the response (refreshExpiresInDays) and in the expiry date stored in the database.
    // Otherwise changing the setting would have no effect, or the client would be told a
    // different lifetime than the server enforces.
    [Fact]
    public async Task Login_ConfiguredRefreshLifetime_StoredTokenExpiresAtNowPlusLifetime()
    {
        // Arrange: a lifetime other than the 7-day default, and a frozen clock so
        // ExpiresAt can be compared exactly.
        // Fake clock: NSubstitute creates a fake IClock whose UtcNow always returns `now`.
        // The real clock moves on during the test, so an exact comparison would be impossible.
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

        // Act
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

    // Checks the response is 200, then reads the three token fields from its JSON body.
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
