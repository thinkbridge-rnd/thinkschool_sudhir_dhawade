using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Services;

public sealed class JwtFactory(IOptions<JwtOptions> options, IClock clock)
{
    public int ExpiresInSeconds => options.Value.AccessMinutes * 60;

    public string Create(int userId)
    {
        var now = clock.UtcNow.UtcDateTime;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.Key));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "quotes-api",
            Audience = "quotes-client",
            Subject = new ClaimsIdentity([
                new Claim("sub", userId.ToString()),
                new Claim("scope", "quotes.write")
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(options.Value.AccessMinutes),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }
}
