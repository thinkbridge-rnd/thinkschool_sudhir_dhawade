using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

internal static class Helpers
{
    internal static StringContent Json(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    // Uses the app's own JwtFactory (like login does), so tests can skip POST /api/auth/login.
    internal static string MintToken(IntegrationFactory factory, int userId = 1)
    {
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
