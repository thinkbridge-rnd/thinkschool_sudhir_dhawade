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

public class AuthSchemeWiringTests(IntegrationFactory factory)
    : IClassFixture<IntegrationFactory>
{
    // A JWT-shaped but undecodable token must be rejected as unauthenticated (401),
    // not crash the authentication pipeline (500) for every endpoint.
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

    // The Entra scheme must be pinned to OUR tenant and OUR app registration;
    // without the audience pin, a token issued for any other app in the tenant is accepted.
    [Fact]
    public void EntraScheme_Configured_PinsIssuerAndAudienceToConfiguredTenantAndApp()
    {
        // Arrange
        var config = factory.Services.GetRequiredService<IConfiguration>();
        var tenantId = config["Entra:TenantId"];
        var audience = config["Entra:Audience"];

        // Act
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

    // The SelfIssued validator must use exactly what JwtFactory signs with (JwtOptions).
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

        // Assert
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
