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

// Real app in memory: missing or bad token -> 401, valid token but not allowed -> 403.
// The refresh-token reuse test also lives here, although it is not a policy test.
public class AuthorizationPolicyTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private HttpClient CreateClient() => factory.CreateClient();

    // includeScope = false builds the token by hand, because JwtFactory always adds quotes.write.
    private string MintToken(bool includeScope = true)
    {
        using var scope = factory.Services.CreateScope();
        var jwtFactory = scope.ServiceProvider.GetRequiredService<JwtFactory>();

        if (includeScope)
            return jwtFactory.Create(userId: 1);

        // Same issuer, audience and signing key as the app, so the token passes
        // authentication. Only the scope claim is missing.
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

    // Without this, anonymous users could create quotes. No Authorization header must
    // give 401 Unauthorized ("log in first").
    [Fact]
    public async Task POST_quotes_without_token_returns_401()
    {
        var client = CreateClient();

        var response = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Seneca", text = "Luck is what happens when preparation meets opportunity." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // A logged-in user whose token lacks scope=quotes.write must not create quotes.
    // We expect 403 Forbidden ("we know who you are, but you may not do this"), not 401.
    // If this returned 201, the scope check in the policy would be missing.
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

    // The happy path: a correct token with the scope must work. Without this test, a
    // policy that rejects everyone would still pass the two tests above.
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

    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = CreateClient();

        var response = await client.DeleteAsync("/api/quotes/1");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Uses the real DateTime.UtcNow, because the app's clock is the real clock too.
    [Fact]
    public async Task POST_quotes_with_expired_token_returns_401()
    {
        var client = CreateClient();

        var opts = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                      Encoding.UTF8.GetBytes(opts.SigningKey));

        // Valid for 15 minutes, starting 25 minutes ago, so it expired 10 minutes ago.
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

    // Each refresh token works once. Replaying a used one must revoke the whole family, so even
    // the newest token stops working and the thief is locked out.
    [Fact]
    public async Task Refresh_after_reuse_returns_401_for_new_token_too()
    {
        var client = CreateClient();

        // 1. Log in to get the first refresh token.
        var loginResp = await client.PostAsync("/api/auth/login",
            JsonBody(new { email = "test@quotes.dev", password = "Passw0rd!" }));
        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginBody    = await loginResp.Content.ReadAsStringAsync();
        var loginJson    = JsonDocument.Parse(loginBody).RootElement;
        var refreshToken1 = loginJson.GetProperty("refreshToken").GetString()!;

        // 2. Normal use: swap token 1 for token 2. Token 1 is now used up.
        var rotateResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken1 }));
        rotateResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var rotateBody    = await rotateResp.Content.ReadAsStringAsync();
        var rotateJson    = JsonDocument.Parse(rotateBody).RootElement;
        var refreshToken2 = rotateJson.GetProperty("refreshToken").GetString()!;

        // 3. Act like an attacker: send the used token 1 again. This must be rejected,
        //    and it triggers reuse detection, which revokes the whole family.
        var reuseResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken1 }));
        reuseResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 4. Token 2 was never used, but it belongs to the same family, so it must be
        //    revoked as well. This is the part that proves the family revocation works.
        var validAfterReuseResp = await client.PostAsync("/api/auth/refresh",
            JsonBody(new { refreshToken = refreshToken2 }));
        validAfterReuseResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Without the ownership rule, any logged-in user could delete anyone's quotes.
    [Fact]
    public async Task DELETE_quote_owned_by_another_user_returns_403()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(includeScope: true));

        var createResp = await client.PostAsync("/api/quotes",
            JsonBody(new { author = "Marcus", text = "The obstacle is the way." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await createResp.Content.ReadAsStringAsync();
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetInt32();

        // Build a valid token for a different user (sub = 99), then try to delete.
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
