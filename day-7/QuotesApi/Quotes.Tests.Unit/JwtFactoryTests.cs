using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

public class JwtFactoryTests
{
    private static readonly DateTimeOffset FrozenNow =
        new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    // Deliberately different from appsettings.json, to prove nothing is hardcoded.
    private static readonly JwtOptions TestJwt = new()
    {
        SigningKey = "unit-test-key-must-be-at-least-32-chars!",
        Issuer = "unit-test-issuer",
        Audience = "unit-test-audience",
        AccessTokenLifetime = TimeSpan.FromMinutes(15)
    };

    private static JwtFactory BuildFactory(TimeSpan? accessTokenLifetime = null)
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FrozenNow);

        var options = Options.Create(TestJwt with
        {
            AccessTokenLifetime = accessTokenLifetime ?? TestJwt.AccessTokenLifetime
        });

        return new JwtFactory(options, clock);
    }

    // Validates with TestJwt's issuer/audience/key: fails if JwtFactory ignores options.
    private static JsonWebToken ParseToken(string raw)
    {
        var handler = new JsonWebTokenHandler();
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwt.SigningKey));

        var result = handler.ValidateTokenAsync(raw, new TokenValidationParameters
        {
            ValidIssuer       = TestJwt.Issuer,
            ValidAudience     = TestJwt.Audience,
            IssuerSigningKey  = signingKey,
            ValidAlgorithms   = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime  = false
        }).GetAwaiter().GetResult();

        result.IsValid.Should().BeTrue("token should be valid");
        return (JsonWebToken)result.SecurityToken;
    }

    [Fact]
    public void Create_ReturnsNonEmptyToken()
    {
        var factory = BuildFactory();

        var token = factory.Create(userId: 1);

        token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Create_TokenContainsSubClaim()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 42));

        jwt.Subject.Should().Be("42");
    }

    [Fact]
    public void Create_TokenContainsScopeQuotesWrite()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.GetClaim("scope").Value.Should().Be("quotes.write");
    }

    [Fact]
    public void Create_IssuerAndAudienceComeFromOptions()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.Issuer.Should().Be(TestJwt.Issuer);
        jwt.Audiences.Should().Equal(TestJwt.Audience);
    }

    [Fact]
    public void Create_TokenExpiresAfterConfiguredLifetime()
    {
        var factory = BuildFactory(accessTokenLifetime: TimeSpan.FromMinutes(15));

        var jwt = ParseToken(factory.Create(userId: 1));

        jwt.ValidTo.Should().Be(FrozenNow.UtcDateTime.AddMinutes(15));
    }

    [Fact]
    public void Create_UsesFrozenClockTime()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.IssuedAt.Should().Be(FrozenNow.UtcDateTime);
    }

    [Fact]
    public void ExpiresInSeconds_MatchesAccessTokenLifetime()
    {
        var factory = BuildFactory(accessTokenLifetime: TimeSpan.FromMinutes(30));

        factory.ExpiresInSeconds.Should().Be(1800);
    }
}
