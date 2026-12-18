using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Small shared helpers for tests that use IntegrationFactory (the SQLite test host):
// build a JSON request body, and log a test client in with a valid access token.
internal static class Helpers
{
    // Turns any object (usually an anonymous object like new { email, password })
    // into a JSON request body with Content-Type: application/json.
    internal static StringContent Json(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    // Creates a valid access token for userId using the app's own JwtFactory, the same
    // code the login endpoint uses. This lets a test call protected endpoints without
    // going through POST /api/auth/login first.
    internal static string MintToken(IntegrationFactory factory, int userId = 1)
    {
        // JwtFactory is registered in DI, so resolve it from a scope of the test host.
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider
            .GetRequiredService<JwtFactory>()
            .Create(userId);
    }

    // Adds "Authorization: Bearer <token>" to every request this client sends from now on.
    // Calling it again with another userId switches the client to that user.
    internal static void Authorize(HttpClient client, IntegrationFactory factory, int userId = 1) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(factory, userId));
}
