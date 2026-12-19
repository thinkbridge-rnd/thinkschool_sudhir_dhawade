using System.Text;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authorization;

namespace Quotes.Tests.Unit;

// The selector only routes: wrong routing gives Entra users 401, and throwing on junk input
// would turn a bad header into a 500.
public class AuthSchemeSelectorTests
{
    private const string EntraIssuer =
        "https://login.microsoftonline.com/2f6296ae-8f71-43ab-bb96-5e9a85fa7e06/v2.0";

    // Builds a real, readable JWT with the given issuer.
    // The selector never validates the signature, so any key will do.
    private static string TokenIssuedBy(string issuer) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = "any",
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("selector-test-key-at-least-32-chars!!")),
                SecurityAlgorithms.HmacSha256)
        });

    // Missing, empty, non-Bearer or broken headers must NOT crash the selector.
    // They go to SelfIssued, which then rejects them with a normal 401.
    // "aaa.bbb.ccc" looks like a JWT (three parts) but can't be decoded. If the selector
    // let that exception escape, the request would fail with a 500.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer not-a-jwt")]
    [InlineData("Bearer aaa.bbb.ccc")]
    public void Select_HeaderWithoutReadableBearerToken_ReturnsSelfIssued(string? header)
    {
        var scheme = AuthSchemeSelector.Select(header);

        scheme.Should().Be(AuthSchemeSelector.SelfIssued);
    }

    [Fact]
    public void Select_SelfIssuedToken_ReturnsSelfIssued()
    {
        var header = $"Bearer {TokenIssuedBy("quotes-api")}";

        var scheme = AuthSchemeSelector.Select(header);

        scheme.Should().Be(AuthSchemeSelector.SelfIssued);
    }

    // Tokens from login.microsoftonline.com must go to the Entra scheme. The second case
    // uses upper case, because host names are case-insensitive.
    [Theory]
    [InlineData(EntraIssuer)]
    [InlineData("https://LOGIN.MICROSOFTONLINE.COM/tenant/v2.0")]
    public void Select_EntraIssuedToken_ReturnsEntra(string issuer)
    {
        var header = $"Bearer {TokenIssuedBy(issuer)}";

        var scheme = AuthSchemeSelector.Select(header);

        scheme.Should().Be(AuthSchemeSelector.Entra);
    }

    // RFC 7235: the auth scheme name is case-insensitive, and the JwtBearer handler
    // accepts "bearer". A valid Entra token sent as "bearer ..." must still reach Entra.
    [Theory]
    [InlineData("bearer")]
    [InlineData("BEARER")]
    public void Select_EntraTokenWithNonCanonicalSchemeCasing_ReturnsEntra(string schemeName)
    {
        var header = $"{schemeName} {TokenIssuedBy(EntraIssuer)}";

        var scheme = AuthSchemeSelector.Select(header);

        scheme.Should().Be(AuthSchemeSelector.Entra);
    }
}
