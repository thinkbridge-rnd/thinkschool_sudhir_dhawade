using Microsoft.IdentityModel.JsonWebTokens;

namespace QuotesApi.Authorization;

// Decides which JWT bearer scheme should validate a request, based on who minted the token.
// Reads the raw 'iss' claim WITHOUT validating anything — this is routing only;
// the selected scheme still validates signature, issuer, audience and lifetime.
public static class AuthSchemeSelector
{
    public const string SelfIssued = "SelfIssued";
    public const string Entra = "Entra";

    private const string BearerPrefix = "Bearer ";

    public static string Select(string? authorizationHeader)
    {
        // Auth scheme names are case-insensitive (RFC 7235) — "bearer x" is valid.
        if (authorizationHeader?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            var raw = authorizationHeader[BearerPrefix.Length..].Trim();
            if (TryReadIssuer(raw, out var issuer) &&
                issuer.Contains("microsoftonline.com", StringComparison.OrdinalIgnoreCase))
                return Entra;
        }
        // Anything unreadable goes to SelfIssued, which rejects it with a normal 401.
        return SelfIssued;
    }

    private static bool TryReadIssuer(string raw, out string issuer)
    {
        issuer = string.Empty;
        var handler = new JsonWebTokenHandler();

        // CanReadToken only checks the JWT *shape*; decoding can still fail
        // (e.g. "aaa.bbb.ccc"), and an exception here would turn into a 500.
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
