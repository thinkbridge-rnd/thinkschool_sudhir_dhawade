using Microsoft.IdentityModel.JsonWebTokens;

namespace QuotesApi.Authorization;

// The API accepts tokens from two issuers: its own login endpoint ("SelfIssued") and
// Microsoft Entra ID ("Entra"). Each needs a different validator (different keys, issuer,
// audience). This class decides which validator gets the request.
//
// It only READS the token's 'iss' (issuer) claim, without checking the signature. That is
// safe because this is just routing: the chosen validator then fully checks signature,
// issuer, audience and expiry. A forged token that claims to be from Entra is still
// rejected by the Entra validator.
public static class AuthSchemeSelector
{
    public const string SelfIssued = "SelfIssued";
    public const string Entra = "Entra";

    private const string BearerPrefix = "Bearer ";

    // authorizationHeader: the raw "Authorization" header, e.g. "Bearer eyJhbGciOi...".
    public static string Select(string? authorizationHeader)
    {
        // The word "Bearer" may be written in any case (RFC 7235), so "bearer x" is valid too.
        if (authorizationHeader?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            var raw = authorizationHeader[BearerPrefix.Length..].Trim();
            // Entra issuers look like https://login.microsoftonline.com/<tenant>/v2.0
            if (TryReadIssuer(raw, out var issuer) &&
                issuer.Contains("microsoftonline.com", StringComparison.OrdinalIgnoreCase))
                return Entra;
        }
        // Everything else (our own tokens, no header, garbage) goes to SelfIssued. It rejects
        // invalid tokens with a normal 401.
        return SelfIssued;
    }

    // Tries to read the 'iss' claim. Returns false instead of throwing for anything that
    // isn't a readable JWT.
    private static bool TryReadIssuer(string raw, out string issuer)
    {
        issuer = string.Empty;
        var handler = new JsonWebTokenHandler();

        // CanReadToken only checks the SHAPE (three parts separated by dots). Decoding can
        // still fail, e.g. for "aaa.bbb.ccc". An exception here would turn a bad token
        // into a 500 instead of a 401, so it is caught below.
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
