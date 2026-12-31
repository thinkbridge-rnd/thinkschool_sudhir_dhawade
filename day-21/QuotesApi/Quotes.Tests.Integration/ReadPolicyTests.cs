using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Quotes.Tests.Integration;

// Production enforces the Quotes.Read app role on reads. Tests run as Development, where it is off,
// so each test here turns it on.
public class ReadPolicyTests(IntegrationFactory factory) : IClassFixture<IntegrationFactory>
{
    private WebApplicationFactory<Program> Enforced(string? role = null) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Auth:RequireReadRole", "true");
            if (role is null) return;
            b.ConfigureTestServices(s => s
                .AddAuthentication(o => o.DefaultScheme = o.DefaultAuthenticateScheme = "Test")
                .AddScheme<RoleOptions, RoleHandler>("Test", o => o.Role = role));
        });

    [Theory]
    [InlineData("/api/quotes")]
    [InlineData("/api/quotes/1")]
    public async Task Get_NoToken_Returns401(string url)
    {
        var response = await Enforced().CreateClient().GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // A logged-in user is not the proxy: their own token has no app role.
    [Theory]
    [InlineData("/api/quotes")]
    [InlineData("/api/quotes/1")]
    public async Task Get_UserToken_Returns403(string url)
    {
        var client = Enforced().CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Helpers.MintToken(factory));

        (await client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("Quotes.Read", HttpStatusCode.OK)]
    [InlineData("Quotes.Other", HttpStatusCode.Forbidden)]
    public async Task Get_AppRole_DecidesAccess(string role, HttpStatusCode expected)
    {
        var response = await Enforced(role).CreateClient().GetAsync("/api/quotes");
        response.StatusCode.Should().Be(expected);
    }

    private sealed class RoleOptions : AuthenticationSchemeOptions { public string Role { get; set; } = ""; }

    private sealed class RoleHandler(
        IOptionsMonitor<RoleOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<RoleOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("roles", Options.Role)], "Test"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, "Test")));
        }
    }
}
