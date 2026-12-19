using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Services;

// Singleton reading IOptions, so it signs with exactly what SelfIssuedJwtBearerSetup validates.
public sealed class JwtFactory(IOptions<JwtOptions> options, IClock clock)
{
    public int ExpiresInSeconds => (int)options.Value.AccessTokenLifetime.TotalSeconds;

    public string Create(int userId)
    {
        var jwt = options.Value;
        var now = clock.UtcNow.UtcDateTime;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,       // who created the token ("quotes-api")
            Audience = jwt.Audience,   // who the token is meant for ("quotes-client")
            Subject = new ClaimsIdentity([
                new Claim("sub", userId.ToString()),
                // Every logged-in user gets quotes.write (checked by "can-edit-quotes").
                new Claim("scope", "quotes.write")
            ]),
            IssuedAt = now,
            NotBefore = now,           // not valid before this moment
            Expires = now + jwt.AccessTokenLifetime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }
}
