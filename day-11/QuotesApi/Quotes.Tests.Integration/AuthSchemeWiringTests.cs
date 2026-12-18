using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authorization;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// The app accepts two kinds of access token:
// - "SelfIssued": tokens the app creates itself at /api/auth/login (signed with Jwt:SigningKey).
// - "Entra": tokens issued by Microsoft Entra ID (Azure AD) for our app registration.
// AuthSchemeSelector looks at each incoming token and picks the right validator (scheme).
// These tests check that both validators are set up safely, because a mistake here lets
// forged or foreign tokens in, and nothing else would notice until it was exploited.
public class AuthSchemeWiringTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // A token that looks like a JWT (three parts with dots) but cannot be decoded must be
    // rejected as unauthenticated (401). It must not crash the authentication pipeline
    // with a 500, which would take down every protected endpoint for that request.
    [Fact]
    public async Task PostQuotes_MalformedJwtShapedBearerToken_Returns401()
    {
        // Arrange
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "aaa.bbb.ccc");

        // Act
        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // The Entra scheme must be pinned to OUR tenant and OUR app registration.
    // Without the issuer pin, tokens from any Entra tenant could be accepted; without the
    // audience pin, a token issued for any other app in our tenant would be accepted.
    // This reads the configured options straight from DI (no HTTP call) and compares them
    // with the Entra section of appsettings.json. ClockSkew zero means an expired token
    // is refused right away, not after the default 5 minutes of grace.
    [Fact]
    public void EntraScheme_Configured_PinsIssuerAndAudienceToConfiguredTenantAndApp()
    {
        // Arrange
        var config = factory.Services.GetRequiredService<IConfiguration>();
        var tenantId = config["Entra:TenantId"];
        var audience = config["Entra:Audience"];

        // Act: JwtBearerOptions are NAMED options (one per scheme), so read them by name.
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.Entra);

        // Assert
        var expectedIssuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        options.Authority.Should().Be(expectedIssuer);
        options.TokenValidationParameters.ValidIssuer.Should().Be(expectedIssuer);
        options.TokenValidationParameters.ValidAudience.Should().Be(audience).And.NotBeNullOrEmpty();
        options.TokenValidationParameters.ClockSkew.Should().Be(TimeSpan.Zero);
        options.MapInboundClaims.Should().BeFalse();
    }

    // The SelfIssued validator must check exactly what JwtFactory signs with (JwtOptions):
    // same issuer, audience and key, and only the HS256 algorithm. If they drift apart,
    // every login token is rejected (users locked out), or a token signed some other way
    // could be accepted.
    // JwtBearerOptions are NAMED options (one per scheme). IOptions<T> only returns the
    // unnamed default instance, so reading a scheme's options needs IOptionsMonitor<T>.Get(name).
    [Fact]
    public void SelfIssuedScheme_Configured_UsesIssuerAudienceAndKeyFromJwtOptions()
    {
        // Arrange
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

        // Act
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.SelfIssued);

        // Assert: also compare with the literal values, so the test fails if both sides
        // were accidentally empty.
        var tvp = options.TokenValidationParameters;
        tvp.ValidIssuer.Should().Be(jwt.Issuer).And.Be("quotes-api");
        tvp.ValidAudience.Should().Be(jwt.Audience).And.Be("quotes-client");
        tvp.IssuerSigningKey.Should().BeOfType<SymmetricSecurityKey>()
            .Which.Key.Should().Equal(Encoding.UTF8.GetBytes(jwt.SigningKey));
        tvp.ValidAlgorithms.Should().Equal(SecurityAlgorithms.HmacSha256);
        tvp.ClockSkew.Should().Be(TimeSpan.Zero);
        options.MapInboundClaims.Should().BeFalse();
    }
}
