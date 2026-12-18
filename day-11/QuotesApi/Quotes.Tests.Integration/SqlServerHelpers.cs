using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// The same helpers as Helpers.cs, but for tests that use SqlServerFactory
// (the real SQL Server container) instead of IntegrationFactory.
internal static class SqlServerHelpers
{
    // Turns any object into a JSON request body (Content-Type: application/json).
    internal static StringContent Json(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    // Creates a valid access token for userId with the app's own JwtFactory, so a test
    // can call protected endpoints without logging in first.
    internal static string MintToken(SqlServerFactory factory, int userId = 1)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider
            .GetRequiredService<JwtFactory>()
            .Create(userId);
    }

    // Adds "Authorization: Bearer <token>" to every request this client sends from now on.
    internal static void Authorize(HttpClient client, SqlServerFactory factory, int userId = 1) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(factory, userId));
}
