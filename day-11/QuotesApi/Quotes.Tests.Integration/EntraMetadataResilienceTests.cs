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

// A stub HttpMessageHandler (SequenceHandler) replaces the network, so nothing calls Microsoft.
// Retry tests use a 10 ms base delay instead of 500 ms: fast, and never near the 10 s timeout.
public class EntraMetadataResilienceTests(IntegrationFactory factory, ITestOutputHelper output)
    : IClassFixture<IntegrationFactory>
{
    private static readonly TimeSpan TestBaseDelay = TimeSpan.FromMilliseconds(10);

    private const string MetadataUrl =
        "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration";

    // A short outage (two 503s, then 200) must be hidden from the caller by retries:
    // the caller sees 200, the server was called 3 times, and each retry logged a warning.
    [Fact]
    public async Task EntraMetadataClient_TwoTransient503sThen200_RetriesAndReturns200()
    {
        var handler = new SequenceHandler(
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var (client, logs) = BuildClient(handler);

        var response = await client.GetAsync(MetadataUrl);
        WriteLogs(logs);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(3);
        logs.Entries.Where(e => e.Level == LogLevel.Warning &&
                                e.Category == typeof(ResilienceExtensions).FullName)
            .Should().HaveCount(2);
    }

    // A long outage: retries must stop after 4 attempts (1 call + 3 retries), not loop
    // forever, and the caller must get the real failure (503) instead of a fake success.
    [Fact]
    public async Task EntraMetadataClient_Always503_ReturnsFailureAfterFourAttempts()
    {
        // The handler repeats its last status, so it always answers 503.
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable);
        var (client, logs) = BuildClient(handler);

        var response = await client.GetAsync(MetadataUrl);
        WriteLogs(logs);

        // The last failure is returned to the caller, not swallowed.
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        handler.Calls.Should().Be(4);
    }

    // The resilient client only helps if the Entra scheme actually uses it as its
    // "Backchannel" (the HttpClient JwtBearer uses to download metadata). If the wiring is
    // lost, the app silently goes back to a plain client with no retries.
    // NotNull alone is weak: JwtBearer's post-configure creates a default Backchannel when
    // none is set. So also prove requests go through the named client's handler.
    [Fact]
    public async Task EntraScheme_Configured_UsesEntraMetadataClientAsBackchannel()
    {
        // Point the named client at the stub handler inside the real app.
        var handler = new SequenceHandler(HttpStatusCode.OK);
        using var app = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddHttpClient(ResilienceExtensions.EntraMetadataClient)
                .ConfigurePrimaryHttpMessageHandler(() => handler)));

        // Send a request through the Entra scheme's Backchannel.
        var options = app.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.Entra);
        var response = await options.Backchannel.GetAsync(MetadataUrl);

        // The stub saw exactly one call, so the Backchannel is the named client.
        options.Backchannel.Should().NotBeNull();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(1);
    }

    // Self-issued tokens are checked with a local key, so that scheme must never try to
    // download Entra metadata. An Authority would make it do that.
    [Fact]
    public void SelfIssuedScheme_Configured_DoesNotUseEntraMetadataClient()
    {
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(AuthSchemeSelector.SelfIssued);

        options.Authority.Should().BeNull();
    }

    // Builds just the named HttpClient (no app host) with the app's real resilience setup
    // (AddEntraMetadataHttpClient), the fast test delay, the stub handler in place of the
    // network, and log capture.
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

    // Stands in for the network: returns the given status codes in order, then repeats the last.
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
