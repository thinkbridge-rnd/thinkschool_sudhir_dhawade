using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

internal static class SqlServerHelpers
{
    internal static StringContent Json(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    internal static string MintToken(SqlServerFactory factory, int userId = 1)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider
            .GetRequiredService<JwtFactory>()
            .Create(userId);
    }

    internal static void Authorize(HttpClient client, SqlServerFactory factory, int userId = 1) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", MintToken(factory, userId));
}
