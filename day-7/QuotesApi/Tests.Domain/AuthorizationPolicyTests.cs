using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Services;

namespace Tests.Domain;

// Integration tests that boot the real app in-memory and verify
// that the two authorization policies produce the right HTTP status codes.
public class AuthorizationPolicyTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    // --- helpers -----------------------------------------------------------

    private HttpClient CreateClient() => factory.CreateClient();

    // Mints a self-issued JWT using the same JwtFactory the app uses.
    // includeScope = false simulates a token without quotes.write.
    private string MintToken(bool includeScope = true)
    {
        using var scope = factory.Services.CreateScope();
        var jwtFactory = scope.ServiceProvider.GetRequiredService<JwtFactory>();

        // JwtFactory.Create always adds scope = quotes.write (after Task 16 change).
        // For the "no scope" case we mint a raw token without that claim.
        if (includeScope)
            return jwtFactory.Create(userId: 1);

        // Build a token without the scope claim directly.
        var opts = scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>().Value;
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                      Encoding.UTF8.GetBytes(opts.SigningKey));

        return new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler()
            .CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
            {
                Issuer = opts.Issuer,
                Audience = opts.Audience,
                Subject = new System.Security.Claims.ClaimsIdentity(
                    [new System.Security.Claims.Claim("sub", "1")]),
                IssuedAt = clock.UtcNow.UtcDateTime,
                NotBefore = clock.UtcNow.UtcDateTime,
                Expires = clock.UtcNow.UtcDateTime.AddMinutes(15),
                SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
            });
    }

    private static StringContent JsonBody(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    // --- Policy 1: can-edit-quotes (scope claim) ---------------------------

    [Fact]
    public async Task POST_quotes_without_token_returns_401()
    {
        var client = CreateClient();

        var response = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Seneca", text = "Luck is what happens when preparation meets opportunity." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task POST_quotes_with_token_missing_scope_returns_403()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(includeScope: false));

        var response = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Seneca", text = "Luck is what happens when preparation meets opportunity." }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task POST_quotes_with_valid_scope_returns_201()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(includeScope: true));

        var response = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Seneca", text = "Luck is what happens when preparation meets opportunity." }));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    // --- Policy 2: can-delete-own-quote (custom requirement) ---------------

    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = CreateClient();

        var response = await client.DeleteAsync("/api/quotes/1");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task POST_quotes_with_expired_token_returns_401()
    {
        var client = CreateClient();

        var opts = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                      Encoding.UTF8.GetBytes(opts.SigningKey));

        // Token expired 10 minutes ago
        var expiredToken = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler()
            .CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
            {
                Issuer = opts.Issuer,
                Audience = opts.Audience,
                Subject = new System.Security.Claims.ClaimsIdentity([
                    new System.Security.Claims.Claim("sub", "1"),
                    new System.Security.Claims.Claim("scope", "quotes.write")
                ]),
                IssuedAt   = DateTime.UtcNow.AddMinutes(-25),
                NotBefore  = DateTime.UtcNow.AddMinutes(-25),
                Expires    = DateTime.UtcNow.AddMinutes(-10),
                SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
            });

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", expiredToken);

        var response = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Seneca", text = "Every new beginning comes from some other beginning's end." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_after_reuse_returns_401_for_new_token_too()
    {
        var client = CreateClient();

        // 1. Login to get a refresh token
        var loginResp = await client.PostAsync("/api/auth/login",
            JsonBody(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginBody    = await loginResp.Content.ReadAsStringAsync();
        var loginJson    = JsonDocument.Parse(loginBody).RootElement;
        var refreshToken1 = loginJson.GetProperty("refreshToken").GetString()!;

        // 2. Rotate once — get a second refresh token
        var rotateResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken1 }));
        rotateResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var rotateBody    = await rotateResp.Content.ReadAsStringAsync();
        var rotateJson    = JsonDocument.Parse(rotateBody).RootElement;
        var refreshToken2 = rotateJson.GetProperty("refreshToken").GetString()!;

        // 3. Replay the already-used refreshToken1 — triggers reuse detection, revokes entire family
        var reuseResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken1 }));
        reuseResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 4. The legitimate refreshToken2 from the same family must also be revoked
        var validAfterReuseResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken2 }));
        validAfterReuseResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DELETE_quote_owned_by_another_user_returns_403()
    {
        // Create a quote as user 1
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(includeScope: true));

        var createResp = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Marcus", text = "The obstacle is the way." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await createResp.Content.ReadAsStringAsync();
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetInt32();

        // Try to delete as a different user (user 99)
        var opts = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var clock = factory.Services.GetRequiredService<IClock>();
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                      Encoding.UTF8.GetBytes(opts.SigningKey));
        var otherToken = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler()
            .CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
            {
                Issuer = opts.Issuer,
                Audience = opts.Audience,
                Subject = new System.Security.Claims.ClaimsIdentity([
                    new System.Security.Claims.Claim("sub", "99"),
                    new System.Security.Claims.Claim("scope", "quotes.write")
                ]),
                IssuedAt = clock.UtcNow.UtcDateTime,
                NotBefore = clock.UtcNow.UtcDateTime,
                Expires = clock.UtcNow.UtcDateTime.AddMinutes(15),
                SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
            });

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", otherToken);

        var deleteResp = await client.DeleteAsync($"/api/quotes/{id}");

        deleteResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
