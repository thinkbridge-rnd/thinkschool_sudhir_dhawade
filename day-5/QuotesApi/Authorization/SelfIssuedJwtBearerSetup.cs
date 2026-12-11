using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace QuotesApi.Authorization;

// Configures the "SelfIssued" JwtBearer scheme from the same validated JwtOptions that
// JwtFactory signs with, so issuer/audience/key cannot drift apart. JwtBearerOptions are
// named options (one per scheme): this only touches the SelfIssued instance.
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
            ValidAlgorithms  = [SecurityAlgorithms.HmacSha256],
            ClockSkew        = TimeSpan.Zero
        };
    }

    public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);
}
