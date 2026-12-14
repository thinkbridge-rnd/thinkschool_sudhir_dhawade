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

    // Mints a self-issued access token using the app's real JwtFactory.
    internal static string MintToken(IntegrationFactory factory, int userId = 1)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider
            .GetRequiredService<JwtFactory>()
            .Create(userId);
    }

    internal static void Authorize(HttpClient client, IntegrationFactory factory, int userId = 1) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(factory, userId));
}
