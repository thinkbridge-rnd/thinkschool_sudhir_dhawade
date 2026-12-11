using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Quotes.Tests.Integration;

// ValidateOnStart: bad configuration must stop the host from booting,
// instead of surfacing later on the first login or refresh.
public class OptionsValidationTests
{
    // "" stands in for "missing": tests run as Development, so a key in the developer's
    // user-secrets would otherwise be loaded. An empty value fails [Required] the same way.
    [Theory]
    [InlineData("")]
    [InlineData("0123456789012345678901234567890")] // 31 chars, one short of [MinLength(32)]
    public void Startup_InvalidJwtSigningKey_ThrowsOptionsValidationException(string signingKey)
    {
        signingKey.Length.Should().BeLessThan(32);

        var ex = StartWith("Jwt:SigningKey", signingKey);

        ex.Should().BeOfType<OptionsValidationException>()
            .Which.OptionsType.Should().Be(typeof(QuotesApi.Services.JwtOptions));
    }

    [Fact]
    public void Startup_ZeroRefreshTokenLifetime_ThrowsOptionsValidationException()
    {
        var ex = StartWith("RefreshToken:Lifetime", "00:00:00");

        ex.Should().BeOfType<OptionsValidationException>()
            .Which.OptionsType.Should().Be(typeof(QuotesApi.Services.RefreshTokenOptions));
    }

    [Fact]
    public void Startup_ValidConfiguration_Boots()
    {
        using var factory = new IntegrationFactory();

        var act = () => factory.CreateClient();

        act.Should().NotThrow();
    }

    private static Exception? StartWith(string key, string value)
    {
        using var baseFactory = new IntegrationFactory();
        using var factory = baseFactory.WithWebHostBuilder(b => b.UseSetting(key, value));

        return Record.Exception(() => factory.CreateClient());
    }
}
