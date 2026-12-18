using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace QuotesApi.Services;

// Creates the API's own access tokens (JWTs) after a successful login or refresh.
//
// A JWT is a signed piece of JSON that says "this is user 5, allowed to write quotes, valid
// until 10:15". The client sends it with every request. The server can trust it without a
// database lookup because only the server knows the signing key: change one character of the
// token and the signature no longer matches.
//
// Registered as a singleton and reads IOptions (settings read once at startup), so it always
// signs with the same key, issuer and audience that the "SelfIssued" validator checks
// (see Authorization/SelfIssuedJwtBearerSetup.cs).
public sealed class JwtFactory(IOptions<JwtOptions> options, IClock clock)
{
    // Access token lifetime in seconds (Jwt:AccessTokenLifetime, 15 minutes), sent to the
    // client as "expiresIn" so it knows when to refresh.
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
                // "sub" = subject = the user id. Used as the owner of the quotes they create.
                new Claim("sub", userId.ToString()),
                // Permission checked by the "can-edit-quotes" policy. Every logged-in user
                // gets it.
                new Claim("scope", "quotes.write")
            ]),
            IssuedAt = now,
            NotBefore = now,           // not valid before this moment
            Expires = now + jwt.AccessTokenLifetime,
            // HMAC-SHA256: the same secret key signs and verifies (symmetric).
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }
}
