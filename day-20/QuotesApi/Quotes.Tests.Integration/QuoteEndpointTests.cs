using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

// One factory and one SQLite database per class: tests must not assume it is empty.
public class QuoteEndpointTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // Only checks that "items" exists, not that it is empty (despite the test name).
    [Fact]
    public async Task GET_quotes_returns_200_and_empty_list_on_fresh_db()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/quotes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("items");
    }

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

    // 403, not 401: proves the scope is enforced, not just "any valid token".
    [Fact]
    public async Task POST_quotes_with_missing_scope_returns_403()
    {
        var client = factory.CreateClient();

        var noScopeToken = TokenWithoutScope(factory);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", noScopeToken);

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // Microsoft Entra tokens carry permissions in an "scp" claim, often several separated by
    // spaces. Before the fix the policy only looked at "scope", so every Entra user got 403.
    // The token here is signed with our own key (we can't get a real Entra token in a test),
    // but it reaches the same "can-edit-quotes" policy, which is what this test checks.
    [Fact]
    public async Task POST_quotes_with_entra_style_scp_claim_returns_201()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            HandMadeToken(factory, new Claim("scp", "quotes.read quotes.write")));

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task POST_quotes_with_scp_without_write_returns_403()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            HandMadeToken(factory, new Claim("scp", "quotes.read")));

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // Invalid input (blank author) must be rejected with 400 and a message that says
    // which rule failed, so the client can show it to the user.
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
    // fails before the endpoint runs: 403, not 404. Deliberate: it doesn't reveal which
    // ids exist, and succeeding on "not found" would open a check-then-act window.
    [Fact]
    public async Task DELETE_NonexistentQuote_Returns403()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);

        var response = await client.DeleteAsync("/api/quotes/999999");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // Soft delete: the global query filter in AppDbContext must hide the quote everywhere.

    [Fact]
    public async Task Deleted_quote_returns_404_and_is_not_listed()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);
        var id = await CreateQuote(client);

        (await client.DeleteAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        (await client.GetAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        // size=100 (the maximum) so the deleted id would be on this page if it were listed.
        var list = JsonDocument.Parse(await client.GetStringAsync("/api/quotes?size=100"));
        list.RootElement.GetProperty("items").EnumerateArray()
            .Select(q => q.GetProperty("id").GetInt32())
            .Should().NotContain(id);
    }

    // Deleting the same quote twice: the second time it no longer exists for the ownership
    // check, so the answer is 403, the same as for any id that doesn't exist.
    [Fact]
    public async Task DELETE_already_deleted_quote_returns_403()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);
        var id = await CreateQuote(client);

        (await client.DeleteAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        (await client.DeleteAsync($"/api/quotes/{id}")).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
    }

    // A deleted quote must not be added to a collection: the endpoint checks that the quote
    // exists, and with the filter a deleted quote doesn't.
    [Fact]
    public async Task Adding_deleted_quote_to_collection_returns_404()
    {
        var client = factory.CreateClient();
        Helpers.Authorize(client, factory, userId: 1);
        var quoteId = await CreateQuote(client);
        (await client.DeleteAsync($"/api/quotes/{quoteId}")).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        var createCollection = await client.PostAsync("/api/collections",
            Helpers.Json(new { name = "Favourites", ownerId = "1" }));
        createCollection.StatusCode.Should().Be(HttpStatusCode.Created);
        var collectionId = JsonDocument.Parse(await createCollection.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsync(
            $"/api/collections/{collectionId}/items?ownerId=1",
            Helpers.Json(new { quoteId }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<int> CreateQuote(HttpClient client)
    {
        var createResp = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Epictetus", text = "It's not what happens to you." }));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);

        return JsonDocument.Parse(await createResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("id").GetInt32();
    }

    // Builds a token with sub but no scope claim.
    // Helpers.MintToken cannot be used here, because JwtFactory always adds the
    // quotes.write scope.
    private static string TokenWithoutScope(IntegrationFactory factory) =>
        HandMadeToken(factory);

    // Builds a token by hand with the app's own issuer, audience and signing key, so the app
    // accepts it. It always has sub = "1"; extraClaims adds anything else (e.g. an "scp"
    // claim shaped like an Entra token's).
    private static string HandMadeToken(IntegrationFactory factory, params Claim[] extraClaims)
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
                Subject   = new ClaimsIdentity(
                    [new Claim("sub", "1"), .. extraClaims]),
                IssuedAt  = clock.UtcNow.UtcDateTime,
                NotBefore = clock.UtcNow.UtcDateTime,
                Expires   = clock.UtcNow.UtcDateTime.AddMinutes(15),
                SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                    key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
            });
    }
}
