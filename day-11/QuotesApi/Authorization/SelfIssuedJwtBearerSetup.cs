using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace QuotesApi.Authorization;

// Tells the "SelfIssued" authentication scheme how to validate the tokens our own login
// endpoint creates.
//
// It reads the same JwtOptions that JwtFactory uses to SIGN tokens. Because both sides take
// the key, issuer and audience from one place, they can never get out of sync (which would
// make every login token be rejected).
//
// There is one JwtBearerOptions instance per scheme name ("named options"). This class is
// called for each of them and only changes the SelfIssued one; Entra is configured in
// ServiceExtensions.
public sealed class SelfIssuedJwtBearerSetup(IOptions<JwtOptions> jwtOptions)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != AuthSchemeSelector.SelfIssued)
            return;

        var jwt = jwtOptions.Value;
        // Keep claim names as they are in the token ("sub", "scope") instead of renaming
        // them to long Microsoft claim-type URLs.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            // The token must say it came from us and is meant for our client.
            ValidIssuer      = jwt.Issuer,
            ValidAudience    = jwt.Audience,
            // The signature must match our secret key.
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            // Accept only HMAC-SHA256. Blocks tricks where an attacker sends a token that
            // claims a different (weaker, or "none") algorithm.
            ValidAlgorithms  = [SecurityAlgorithms.HmacSha256],
            // No grace period after expiry (the default would be 5 extra minutes).
            ClockSkew        = TimeSpan.Zero
        };
    }

    // Called for the unnamed (default) options; forwards to the method above.
    public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);
}
