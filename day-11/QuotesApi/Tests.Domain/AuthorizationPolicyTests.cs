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

// Integration tests for security. They start the real app in memory (see
// CustomWebApplicationFactory) and send real HTTP requests, so the whole pipeline is
// tested: authentication (who are you? missing/bad token -> 401) and authorization
// (are you allowed? valid token but not allowed -> 403).
// Two policies are covered:
//   "can-edit-quotes"      - the token must have the claim scope = "quotes.write".
//   "can-delete-own-quote" - you may only delete a quote you created (OwnQuoteHandler).
// The refresh-token reuse detection is also tested here.
public class AuthorizationPolicyTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    // --- helpers -----------------------------------------------------------

    private HttpClient CreateClient() => factory.CreateClient();

    // Creates a signed access token (JWT) for user 1, without going through /login.
    // includeScope = true: uses the app's own JwtFactory, exactly like login does.
    // includeScope = false: builds the token by hand without the "scope" claim, to act
    // like a valid user whose token lacks the quotes.write permission.
    private string MintToken(bool includeScope = true)
    {
        // JwtFactory and the options are services of the running app. We create a DI scope
        // to get them, the same way a request would.
        using var scope = factory.Services.CreateScope();
        var jwtFactory = scope.ServiceProvider.GetRequiredService<JwtFactory>();

        // JwtFactory.Create always adds scope = quotes.write, so it can't make a token
        // without it. For the "no scope" case we build the token ourselves below.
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

    // Turns any object into a JSON request body.
    private static StringContent JsonBody(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    // --- Policy 1: can-edit-quotes (scope claim) ---------------------------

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

    // --- Policy 2: can-delete-own-quote (custom requirement) ---------------

    // Anonymous users must not be able to delete anything: no token gives 401.
    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = CreateClient();

        var response = await client.DeleteAsync("/api/quotes/1");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // A stolen or old token must stop working once it expires. We build a token that is
    // correctly signed and has the scope, but expired 10 minutes ago, and expect 401.
    // If lifetime checking were turned off, this would return 201.
    // (It uses the real DateTime.UtcNow, because the app's clock is the real clock too.)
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

    // Refresh-token theft protection ("reuse detection"). Each refresh token can be used
    // only once; using it returns a new one. If an OLD, already-used token comes back,
    // someone has probably stolen it. The server then revokes the whole "family" (every
    // token from that login), so even the newest token stops working and the thief is
    // locked out. Uses the seeded user test@quotes.dev / Passw0rd!.
    // (This tests the /api/auth endpoints, not an authorization policy, but it lives here.)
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
    // User 1 creates a quote, then user 99 (valid token, correct scope) tries to delete
    // it. OwnQuoteHandler sees that the owner is not user 99 and denies it: 403.
    [Fact]
    public async Task DELETE_quote_owned_by_another_user_returns_403()
    {
        // Create a quote as user 1 and read its id from the response.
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
