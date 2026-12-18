using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

// Unit tests for JwtFactory, which creates the access tokens handed out by
// /api/auth/login and /api/auth/refresh. If a token had the wrong issuer, audience,
// expiry or claims, every API call made with it would fail (or a token could live
// too long). These tests build JwtFactory directly, with no web app and no database.
public class JwtFactoryTests
{
    // "Now" is frozen, so expiry and issued-at times can be checked exactly.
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

    // Creates a JwtFactory with a fake clock and the test options.
    // Substitute.For<IClock>() (NSubstitute) makes a fake IClock. ".Returns" says
    // what it should answer, so UtcNow always returns FrozenNow.
    // Options.Create wraps plain options in IOptions<T>, which is what DI normally provides.
    // "TestJwt with { ... }" copies the record and changes only the lifetime.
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
    // ValidateLifetime = false because the token was made at a frozen time (2026-06-01).
    // Depending on today's date, a real check could call it expired or not yet valid.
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

    // Basic smoke test: Create returns some token string.
    [Fact]
    public void Create_ReturnsNonEmptyToken()
    {
        var factory = BuildFactory();

        var token = factory.Create(userId: 1);

        token.Should().NotBeNullOrWhiteSpace();
    }

    // "sub" (subject) is how the API knows WHO is calling, e.g. OwnQuoteHandler compares
    // it with the quote's owner. A wrong sub would let users act as someone else.
    [Fact]
    public void Create_TokenContainsSubClaim()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 42));

        jwt.Subject.Should().Be("42");
    }

    // The "can-edit-quotes" policy requires scope = quotes.write. Without it, logged-in
    // users would get 403 when creating quotes.
    [Fact]
    public void Create_TokenContainsScopeQuotesWrite()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.GetClaim("scope").Value.Should().Be("quotes.write");
    }

    // The API only accepts tokens with the configured issuer and audience. If JwtFactory
    // hardcoded other values, every token would be rejected with 401.
    [Fact]
    public void Create_IssuerAndAudienceComeFromOptions()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.Issuer.Should().Be(TestJwt.Issuer);
        jwt.Audiences.Should().Equal(TestJwt.Audience);
    }

    // Short-lived tokens limit the damage if one is stolen. Expiry must be exactly
    // "now + AccessTokenLifetime" (15 minutes in production config).
    [Fact]
    public void Create_TokenExpiresAfterConfiguredLifetime()
    {
        var factory = BuildFactory(accessTokenLifetime: TimeSpan.FromMinutes(15));

        var jwt = ParseToken(factory.Create(userId: 1));

        jwt.ValidTo.Should().Be(FrozenNow.UtcDateTime.AddMinutes(15));
    }

    // JwtFactory must read the time from IClock, not from DateTime.UtcNow. Otherwise
    // tests (and features that depend on time) could not control "now".
    [Fact]
    public void Create_UsesFrozenClockTime()
    {
        var jwt = ParseToken(BuildFactory().Create(userId: 1));

        jwt.IssuedAt.Should().Be(FrozenNow.UtcDateTime);
    }

    // The login response tells the client "expiresIn" (seconds). It must match the real
    // token lifetime (30 minutes = 1800 seconds), or clients would refresh at the wrong time.
    [Fact]
    public void ExpiresInSeconds_MatchesAccessTokenLifetime()
    {
        var factory = BuildFactory(accessTokenLifetime: TimeSpan.FromMinutes(30));

        factory.ExpiresInSeconds.Should().Be(1800);
    }
}
