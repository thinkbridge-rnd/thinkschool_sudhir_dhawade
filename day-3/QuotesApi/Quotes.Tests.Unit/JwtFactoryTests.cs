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

    private static JwtFactory BuildFactory(int accessMinutes = 15)
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(FrozenNow);

        var options = Options.Create(new JwtOptions
        {
            Key = "unit-test-key-must-be-at-least-32-chars!",
            AccessMinutes = accessMinutes
        });

        return new JwtFactory(options, clock);
    }

    private static JsonWebToken ParseToken(string raw, string key)
    {
        var handler = new JsonWebTokenHandler();
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));

        var result = handler.ValidateTokenAsync(raw, new TokenValidationParameters
        {
            ValidIssuer       = "quotes-api",
            ValidAudience     = "quotes-client",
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
        var factory = BuildFactory();
        const string key = "unit-test-key-must-be-at-least-32-chars!";

        var jwt = ParseToken(factory.Create(userId: 42), key);

        jwt.Subject.Should().Be("42");
    }

    [Fact]
    public void Create_TokenContainsScopeQuotesWrite()
    {
        var factory = BuildFactory();
        const string key = "unit-test-key-must-be-at-least-32-chars!";

        var jwt = ParseToken(factory.Create(userId: 1), key);

        jwt.GetClaim("scope").Value.Should().Be("quotes.write");
    }

    [Fact]
    public void Create_TokenExpiresAfterConfiguredMinutes()
    {
        var factory = BuildFactory(accessMinutes: 15);
        const string key = "unit-test-key-must-be-at-least-32-chars!";

        var jwt = ParseToken(factory.Create(userId: 1), key);

        jwt.ValidTo.Should().Be(FrozenNow.UtcDateTime.AddMinutes(15));
    }

    [Fact]
    public void Create_UsesFrozenClockTime()
    {
        var factory = BuildFactory();
        const string key = "unit-test-key-must-be-at-least-32-chars!";

        var jwt = ParseToken(factory.Create(userId: 1), key);

        jwt.IssuedAt.Should().Be(FrozenNow.UtcDateTime);
    }

    [Fact]
    public void ExpiresInSeconds_MatchesAccessMinutes()
    {
        var factory = BuildFactory(accessMinutes: 30);

        factory.ExpiresInSeconds.Should().Be(1800);
    }
}
