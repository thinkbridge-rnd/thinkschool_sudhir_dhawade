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

// AuthSchemeSelector picks SelfIssued or Entra per token. A mistake in either scheme's setup
// lets forged or foreign tokens in, and nothing else would notice.
public class AuthSchemeWiringTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // A token that looks like a JWT (three parts with dots) but cannot be decoded must be
    // rejected as unauthenticated (401). It must not crash the authentication pipeline
    // with a 500, which would take down every protected endpoint for that request.
    [Fact]
    public async Task PostQuotes_MalformedJwtShapedBearerToken_Returns401()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "aaa.bbb.ccc");

        var response = await client.PostAsync("/api/quotes",
            Helpers.Json(new { author = "Seneca", text = "Luck is preparation." }));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Without the issuer pin any Entra tenant's tokens could pass; without the audience pin,
    // tokens for any other app in our tenant. ClockSkew zero refuses expired tokens at once.
    [Fact]
    public void EntraScheme_Configured_PinsIssuerAndAudienceToConfiguredTenantAndApp()
    {
        var config = factory.Services.GetRequiredService<IConfiguration>();
        var tenantId = config["Entra:TenantId"];
        var audience = config["Entra:Audience"];

        // JwtBearerOptions are NAMED options (one per scheme), so read them by name.
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.Entra);

        var expectedIssuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        options.Authority.Should().Be(expectedIssuer);
        options.TokenValidationParameters.ValidIssuer.Should().Be(expectedIssuer);
        options.TokenValidationParameters.ValidAudience.Should().Be(audience).And.NotBeNullOrEmpty();
        options.TokenValidationParameters.ClockSkew.Should().Be(TimeSpan.Zero);
        options.MapInboundClaims.Should().BeFalse();
    }

    // Must match what JwtFactory signs with, or logins break or foreign tokens pass.
    // IOptions<T> only returns the unnamed instance, so use IOptionsMonitor<T>.Get(name).
    [Fact]
    public void SelfIssuedScheme_Configured_UsesIssuerAudienceAndKeyFromJwtOptions()
    {
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.SelfIssued);

        // Also compare with literal values, so the test fails if both sides were empty.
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
