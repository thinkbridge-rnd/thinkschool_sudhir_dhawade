using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tests.Domain;

// Guards that tests and CI never reach Azure. appsettings.Development.json sets
// KeyVault:Uri and WebApplicationFactory runs as Development, so the factory must
// blank it. If that override stops working, these tests fail before CI ever tries
// to contact Key Vault.
public sealed class AzureIsolationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly IConfigurationRoot _config;

    public AzureIsolationTests(CustomWebApplicationFactory factory) =>
        _config = (IConfigurationRoot)factory.Services.GetRequiredService<IConfiguration>();

    [Fact]
    public void KeyVaultUri_IsBlank_InTests() =>
        _config["KeyVault:Uri"].Should().BeNullOrEmpty();

    [Fact]
    public void AzureMonitorConnectionString_IsBlank_InTests() =>
        _config["AzureMonitor:ConnectionString"].Should().BeNullOrEmpty();

    [Fact]
    public void KeyVaultConfigurationProvider_IsNotRegistered() =>
        _config.Providers
            .Select(p => p.GetType().Name)
            .Should().NotContain(n => n.Contains("KeyVault"));
}
