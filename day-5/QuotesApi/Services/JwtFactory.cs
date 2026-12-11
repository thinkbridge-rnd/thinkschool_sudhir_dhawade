using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Services;

// Singleton, so IOptions (read once): the signer must keep using the same key/issuer/
// audience as the SelfIssued validator, which is also built once from JwtOptions.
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
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity([
                new Claim("sub", userId.ToString()),
                new Claim("scope", "quotes.write")
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + jwt.AccessTokenLifetime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }
}
