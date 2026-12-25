using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace QuotesApi.Authorization;

// Uses the same JwtOptions as JwtFactory, so signing and validation can't drift.
// Called for every scheme name; only configures SelfIssued (Entra is set in ServiceExtensions).
public sealed class SelfIssuedJwtBearerSetup(IOptions<JwtOptions> jwtOptions)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != AuthSchemeSelector.SelfIssued)
            return;

        var jwt = jwtOptions.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer      = jwt.Issuer,
            ValidAudience    = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            // Only HMAC-SHA256: blocks tokens that claim a weaker algorithm or "none".
            ValidAlgorithms  = [SecurityAlgorithms.HmacSha256],
            // No 5-minute grace period after expiry.
            ClockSkew        = TimeSpan.Zero
        };
    }

    public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);
}
