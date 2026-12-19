using Microsoft.IdentityModel.JsonWebTokens;

namespace QuotesApi.Authorization;

// Reads 'iss' WITHOUT validating, only to route to a scheme. Safe because that scheme then
// validates fully: a forged "Entra" token still fails there.
public static class AuthSchemeSelector
{
    public const string SelfIssued = "SelfIssued";
    public const string Entra = "Entra";

    private const string BearerPrefix = "Bearer ";

    public static string Select(string? authorizationHeader)
    {
        // "Bearer" is case-insensitive (RFC 7235).
        if (authorizationHeader?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            var raw = authorizationHeader[BearerPrefix.Length..].Trim();
            if (TryReadIssuer(raw, out var issuer) &&
                issuer.Contains("microsoftonline.com", StringComparison.OrdinalIgnoreCase))
                return Entra;
        }
        // Everything else goes to SelfIssued, which rejects bad tokens with a normal 401.
        return SelfIssued;
    }

    private static bool TryReadIssuer(string raw, out string issuer)
    {
        issuer = string.Empty;
        var handler = new JsonWebTokenHandler();

        // CanReadToken only checks the shape; decoding can still throw (e.g. "aaa.bbb.ccc"),
        // and that must become a 401, not a 500.
        if (!handler.CanReadToken(raw))
            return false;

        try
        {
            issuer = handler.ReadJsonWebToken(raw).Issuer;
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
