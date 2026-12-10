using System.Text;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authorization;

namespace Quotes.Tests.Unit;

public class AuthSchemeSelectorTests
{
    private const string EntraIssuer =
        "https://login.microsoftonline.com/2f6296ae-8f71-43ab-bb96-5e9a85fa7e06/v2.0";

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

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer not-a-jwt")]
    [InlineData("Bearer aaa.bbb.ccc")]
    public void Select_HeaderWithoutReadableBearerToken_ReturnsSelfIssued(string? header)
    {
        // Act
        var scheme = AuthSchemeSelector.Select(header);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.SelfIssued);
    }

    [Fact]
    public void Select_SelfIssuedToken_ReturnsSelfIssued()
    {
        // Arrange
        var header = $"Bearer {TokenIssuedBy("quotes-api")}";

        // Act
        var scheme = AuthSchemeSelector.Select(header);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.SelfIssued);
    }

    [Theory]
    [InlineData(EntraIssuer)]
    [InlineData("https://LOGIN.MICROSOFTONLINE.COM/tenant/v2.0")]
    public void Select_EntraIssuedToken_ReturnsEntra(string issuer)
    {
        // Arrange
        var header = $"Bearer {TokenIssuedBy(issuer)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.Entra);
    }

    // RFC 7235: the auth scheme name is case-insensitive, and the JwtBearer handler
    // accepts "bearer". A valid Entra token sent as "bearer ..." must still reach Entra.
    [Theory]
    [InlineData("bearer")]
    [InlineData("BEARER")]
    public void Select_EntraTokenWithNonCanonicalSchemeCasing_ReturnsEntra(string schemeName)
    {
        // Arrange
        var header = $"{schemeName} {TokenIssuedBy(EntraIssuer)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.Entra);
    }
}
