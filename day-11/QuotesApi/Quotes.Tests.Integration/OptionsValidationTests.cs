using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Quotes.Tests.Integration;

// Fail fast on bad configuration. The app validates its options with ValidateOnStart, so a
// missing or invalid setting stops the app from booting with a clear error. Without it,
// the app would start fine and only fail later, on the first login or refresh in
// production, when real users are affected.
// Each test boots the app with one bad setting and checks that startup throws
// OptionsValidationException for the right options class.
public class OptionsValidationTests
{
    // A signing key that is missing or shorter than 32 characters is too weak for HS256.
    // "" stands in for "missing": tests run as Development, so a key in the developer's
    // user-secrets would otherwise be loaded. An empty value fails [Required] the same way.
    [Theory]
    [InlineData("")]
    [InlineData("0123456789012345678901234567890")] // 31 chars, one short of [MinLength(32)]
    public void Startup_InvalidJwtSigningKey_ThrowsOptionsValidationException(string signingKey)
    {
        // Guard: make sure the test data really is invalid.
        signingKey.Length.Should().BeLessThan(32);

        var ex = StartWith("Jwt:SigningKey", signingKey);

        ex.Should().BeOfType<OptionsValidationException>()
            .Which.OptionsType.Should().Be(typeof(QuotesApi.Services.JwtOptions));
    }

    // A refresh token lifetime of zero would make every refresh token expire immediately,
    // logging every user out. Startup must refuse it.
    [Fact]
    public void Startup_ZeroRefreshTokenLifetime_ThrowsOptionsValidationException()
    {
        var ex = StartWith("RefreshToken:Lifetime", "00:00:00");

        ex.Should().BeOfType<OptionsValidationException>()
            .Which.OptionsType.Should().Be(typeof(QuotesApi.Services.RefreshTokenOptions));
    }

    // Control test: with the normal test configuration the app must boot. This proves the
    // two tests above fail because of the bad value, not because startup is always broken.
    [Fact]
    public void Startup_ValidConfiguration_Boots()
    {
        using var factory = new IntegrationFactory();

        var act = () => factory.CreateClient();

        act.Should().NotThrow();
    }

    // Boots the app with one setting overridden and returns the exception startup threw
    // (or null). CreateClient() is what actually starts the app host.
    // Record.Exception is xUnit's way to catch an exception and return it.
    private static Exception? StartWith(string key, string value)
    {
        using var baseFactory = new IntegrationFactory();
        using var factory = baseFactory.WithWebHostBuilder(b => b.UseSetting(key, value));

        return Record.Exception(() => factory.CreateClient());
    }
}
