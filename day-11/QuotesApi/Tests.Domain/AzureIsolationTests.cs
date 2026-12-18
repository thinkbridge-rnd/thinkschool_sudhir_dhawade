using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tests.Domain;

// Guards that tests and CI never reach Azure. The app loads Key Vault only when
// KeyVault:Uri has a value, and starts the Azure Monitor exporter only when
// AzureMonitor:ConnectionString has a value. No appsettings file sets these any more,
// but a developer or CI machine could still set them as environment variables
// (KeyVault__Uri, AzureMonitor__ConnectionString). As a safety net,
// CustomWebApplicationFactory blanks both values. These tests check that the safety
// net works. If it stops working, these tests fail before CI tries to call Azure
// (and hangs or fails because it has no Azure login).
// Note: on a machine where those variables are NOT set, these tests pass even without
// the safety net, so they really protect the "variable is set" case.
public sealed class AzureIsolationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly IConfigurationRoot _config;

    // Reads the final configuration of the running test app, after every source
    // (json files, env vars, the factory's UseSetting overrides) has been applied.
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
