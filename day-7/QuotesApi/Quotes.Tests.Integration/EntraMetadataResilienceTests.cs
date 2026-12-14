using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuotesApi.Authorization;
using QuotesApi.Extensions;
using Xunit.Abstractions;

namespace Quotes.Tests.Integration;

// Retry tests use a 10ms base delay so they are fast and can never hit the 10s timeout.
// Every captured log line is echoed to the test output (visible with detailed logging).
public class EntraMetadataResilienceTests(IntegrationFactory factory, ITestOutputHelper output)
    : IClassFixture<IntegrationFactory>
{
    private static readonly TimeSpan TestBaseDelay = TimeSpan.FromMilliseconds(10);

    private const string MetadataUrl =
        "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration";

    [Fact]
    public async Task EntraMetadataClient_TwoTransient503sThen200_RetriesAndReturns200()
    {
        // Arrange
        var handler = new SequenceHandler(
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var (client, logs) = BuildClient(handler);

        // Act
        var response = await client.GetAsync(MetadataUrl);
        WriteLogs(logs);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(3);
        logs.Entries.Where(e => e.Level == LogLevel.Warning &&
                                e.Category == typeof(ResilienceExtensions).FullName)
            .Should().HaveCount(2);
    }

    [Fact]
    public async Task EntraMetadataClient_Always503_ReturnsFailureAfterFourAttempts()
    {
        // Arrange
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable);
        var (client, logs) = BuildClient(handler);

        // Act
        var response = await client.GetAsync(MetadataUrl);
        WriteLogs(logs);

        // Assert: the last failure is returned to the caller, not swallowed.
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(4);
    }

    // NotNull alone is weak: JwtBearer's post-configure creates a default Backchannel when
    // none is set. So also prove requests go through the named client's handler.
    [Fact]
    public async Task EntraScheme_Configured_UsesEntraMetadataClientAsBackchannel()
    {
        // Arrange
        var handler = new SequenceHandler(HttpStatusCode.OK);
        using var app = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddHttpClient(ResilienceExtensions.EntraMetadataClient)
                .ConfigurePrimaryHttpMessageHandler(() => handler)));

        // Act
        var options = app.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.Entra);
        var response = await options.Backchannel.GetAsync(MetadataUrl);

        // Assert
        options.Backchannel.Should().NotBeNull();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public void SelfIssuedScheme_Configured_DoesNotUseEntraMetadataClient()
    {
        // Act
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.SelfIssued);

        // Assert: self-issued validates with a local key; Authority stays unset.
        options.Authority.Should().BeNull();
    }

    private (HttpClient Client, CapturingLoggerProvider Logs) BuildClient(HttpMessageHandler handler)
    {
        var logs = new CapturingLoggerProvider();
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(logs));
        services.AddEntraMetadataHttpClient(TestBaseDelay)
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        var client = services.BuildServiceProvider()
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(ResilienceExtensions.EntraMetadataClient);
        return (client, logs);
    }

    private void WriteLogs(CapturingLoggerProvider logs)
    {
        foreach (var e in logs.Entries)
            output.WriteLine($"[{e.Level}] {e.Category}: {e.Message}");
    }

    // Returns the given status codes in order; repeats the last one once exhausted.
    private sealed class SequenceHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private int _calls;
        public int Calls => _calls;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var i = Interlocked.Increment(ref _calls) - 1;
            var status = statuses[Math.Min(i, statuses.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
