using System.Security.Claims;

namespace QuotesApi.Authorization;

// Our tokens use "scope"; Entra uses "scp" with space-separated values. Exact match only:
// "quotes.writer" does not count as "quotes.write".
public static class ScopeClaims
{
    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope")
            .Concat(user.FindAll("scp"))
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);
}
