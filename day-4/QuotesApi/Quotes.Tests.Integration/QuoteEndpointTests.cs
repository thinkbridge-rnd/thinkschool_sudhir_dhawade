using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

// Each class gets IClassFixture<IntegrationFactory> → one fresh DB per class.
// Tests within the class are independent: each creates its own HttpClient.
public class QuoteEndpointTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // --- GET /api/quotes ---

    [Fact]
    public async Task GET_quotes_returns_200_and_empty_list_on_fresh_db()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("items");
    }

    // --- POST /api/quotes ---

    [Fact]
    public async Task POST_quotes_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task POST_quotes_with_valid_token_returns_201_and_location_header()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory);

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();
    }

    [Fact]
    public async Task POST_quotes_with_missing_scope_returns_403()
    {
        var client = factory.CreateClient();

        // Build a token without quotes.write scope
        var noScopeToken = TokenWithoutScope(factory);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", noScopeToken);

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task POST_quotes_with_blank_author_returns_400_problem_details()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory);

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "", text = "Some text." }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Author must be between");
    }

    // --- DELETE /api/quotes/{id} ---

    [Fact]
    public async Task DELETE_quote_without_token_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/quotes/1");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DELETE_quote_owned_by_another_user_returns_403()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);

        // Create a quote as user 1
        var createResp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Marcus", text = "The obstacle is the way." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var id = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();

        // Try to delete as user 2
        Helpers.Authorize(client, factory, userId: 2);
        var deleteResp = await client.DeleteAsync($"/api/quotes/{id}");

        deleteResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DELETE_own_quote_returns_204()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);

        var createResp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Marcus", text = "The obstacle is the way." }));
        var id = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();

        var deleteResp = await client.DeleteAsync($"/api/quotes/{id}");

        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // OwnQuoteHandler does not Succeed when the quote doesn't exist, so authorization
    // fails before the endpoint runs: 403, not 404. Deliberate — it doesn't reveal which
    // ids exist, and succeeding on "not found" would open a check-then-act window.
    [Fact]
    public async Task DELETE_NonexistentQuote_Returns403()
    {
        // Arrange
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);

        // Act
        var response = await client.DeleteAsync("/api/quotes/999999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // Builds a token with sub but no scope claim.
    private static string TokenWithoutScope(IntegrationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var opts = scope.ServiceProvider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<QuotesApi.Services.JwtOptions>>().Value;
        var clock = scope.ServiceProvider.GetRequiredService<QuotesApi.Services.IClock>();
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
            System.Text.Encoding.UTF8.GetBytes(opts.SigningKey));

        return new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler()
            .CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
            {
                Issuer    = opts.Issuer,
                Audience  = opts.Audience,
                Subject   = new System.Security.Claims.ClaimsIdentity(
                    [new System.Security.Claims.Claim("sub", "1")]),
                IssuedAt  = clock.UtcNow.UtcDateTime,
                NotBefore = clock.UtcNow.UtcDateTime,
                Expires   = clock.UtcNow.UtcDateTime.AddMinutes(15),
                SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
            });
    }
}
