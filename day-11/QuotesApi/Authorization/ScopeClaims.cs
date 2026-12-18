using System.Security.Claims;

namespace QuotesApi.Authorization;

// Answers "does this user's token grant permission X?" for BOTH kinds of tokens we accept.
//
// Problem: the two issuers put permissions in different claims.
//   - Our own login tokens:      "scope": "quotes.write"            (see JwtFactory)
//   - Microsoft Entra ID tokens: "scp":   "quotes.read quotes.write"
// Entra also packs several permissions into ONE claim, separated by spaces (the OAuth 2.0
// format). A plain RequireClaim("scope", "quotes.write") misses both cases, so every Entra
// user got 403.
//
// Solution: read every "scope" and "scp" claim, split each value on spaces, and look for an
// exact match. Exact means "quotes.writer" does NOT count as "quotes.write".
public static class ScopeClaims
{
    public static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope")
            .Concat(user.FindAll("scp"))
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);
}
