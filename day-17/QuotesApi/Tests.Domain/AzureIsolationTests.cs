using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tests.Domain;

// Tests and CI must never reach Azure. CustomWebApplicationFactory blanks KeyVault:Uri and
// AzureMonitor:ConnectionString; these tests check that safety net. They only really protect
// machines where KeyVault__Uri / AzureMonitor__ConnectionString are set.
public sealed class AzureIsolationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly IConfigurationRoot _config;

    public AzureIsolationTests(CustomWebApplicationFactory factory) =>
        _config = (IConfigurationRoot)factory.Services.GetRequiredService<IConfiguration>();

    // An empty KeyVault:Uri means Program.cs skips AddAzureKeyVault.
    [Fact]
    public void KeyVaultUri_IsBlank_InTests() =>
        _config["KeyVault:Uri"].Should().BeNullOrEmpty();

    // An empty connection string means no telemetry is sent to Azure Monitor from tests.
    [Fact]
    public void AzureMonitorConnectionString_IsBlank_InTests() =>
        _config["AzureMonitor:ConnectionString"].Should().BeNullOrEmpty();

    // Double check: looks at the list of configuration sources and confirms that no
    // Key Vault source was added, whatever the reason.
    [Fact]
    public void KeyVaultConfigurationProvider_IsNotRegistered() =>
        _config.Providers
            .Select(p => p.GetType().Name)
            .Should().NotContain(n => n.Contains("KeyVault"));
}
