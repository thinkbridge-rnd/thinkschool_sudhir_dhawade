using System.Net;
using System.Text;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesProxy;

namespace QuotesProxy.Tests;

public class QuotesForwarderTests
{
    private const string Scope = "api://quotes/.default";

    [Fact]
    public async Task Read_SendsManagedIdentityToken_AndIgnoresTheUsersToken()
    {
        var api = new FakeApi(HttpStatusCode.OK, """{"items":[]}""");
        var credential = new FakeCredential();
        var request = Request("?page=2&size=5", userToken: "Bearer user-jwt");

        var result = await Forwarder(api, credential).ReadAsync(request, "/api/quotes", default);

        Assert.Equal("https://api.test/api/quotes?page=2&size=5", api.Url);
        Assert.Equal("Bearer mi-token", api.Authorization);
        Assert.Equal(Scope, credential.Scope);
        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal(200, content.StatusCode);
        Assert.Equal("""{"items":[]}""", content.Content);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Read_ApiRefusesTheIdentity_Returns502(HttpStatusCode refused)
    {
        var result = await Forwarder(new FakeApi(refused)).ReadAsync(Request(), "/api/quotes", default);
        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Read_OtherErrors_PassThrough(HttpStatusCode status)
    {
        var result = await Forwarder(new FakeApi(status)).ReadAsync(Request(), "/api/quotes", default);
        Assert.Equal((int)status, Assert.IsType<ContentResult>(result).StatusCode);
    }

    [Fact]
    public async Task Read_NoToken_Returns502_AndNeverCallsTheApi()
    {
        var api = new FakeApi(HttpStatusCode.OK);
        var result = await Forwarder(api, new FakeCredential(fail: true)).ReadAsync(Request(), "/api/quotes", default);

        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(api.Url);
    }

    [Fact]
    public async Task Read_ApiUnreachable_Returns502()
    {
        var result = await Forwarder(new FakeApi(null)).ReadAsync(Request(), "/api/quotes", default);
        Assert.Equal(502, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Theory]
    [InlineData("Bearer user-jwt", "Bearer user-jwt")]
    [InlineData(null, null)]
    public async Task Create_SendsOnlyTheUsersToken(string? userToken, string? expected)
    {
        var api = new FakeApi(HttpStatusCode.Created);
        var credential = new FakeCredential();
        await Forwarder(api, credential).PostAsync(
            Request(userToken: userToken, body: """{"text":"x"}"""), "/api/quotes", forwardUser: true, default);

        Assert.Equal(expected, api.Authorization);
        Assert.Equal("""{"text":"x"}""", api.Body);
        Assert.Equal("application/json", api.ContentType);
        Assert.Null(credential.Scope);
    }

    // A wrong password must reach the login form as 401, not 502.
    [Fact]
    public async Task Login_SendsNoToken_AndPasses401Through()
    {
        var api = new FakeApi(HttpStatusCode.Unauthorized);
        var result = await Forwarder(api).PostAsync(
            Request(userToken: "Bearer user-jwt", body: "{}"), "/api/auth/login", forwardUser: false, default);

        Assert.Null(api.Authorization);
        Assert.Equal(401, Assert.IsType<ContentResult>(result).StatusCode);
    }

    private static QuotesForwarder Forwarder(FakeApi api, FakeCredential? credential = null) =>
        new(new HttpClient(api) { BaseAddress = new Uri("https://api.test") },
            credential ?? new FakeCredential(), new ProxyOptions(Scope), NullLogger<QuotesForwarder>.Instance);

    private static HttpRequest Request(string query = "", string? userToken = null, string body = "")
    {
        var request = new DefaultHttpContext().Request;
        request.QueryString = new QueryString(query);
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        if (userToken is not null) request.Headers[QuotesForwarder.UserTokenHeader] = userToken;
        return request;
    }

    private sealed class FakeCredential(bool fail = false) : TokenCredential
    {
        public string? Scope { get; private set; }

        public override AccessToken GetToken(TokenRequestContext context, CancellationToken ct)
        {
            if (fail) throw new AuthenticationFailedException("no identity");
            Scope = context.Scopes.Single();
            return new AccessToken("mi-token", DateTimeOffset.MaxValue);
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext context, CancellationToken ct) =>
            new(GetToken(context, ct));
    }

    private sealed class FakeApi(HttpStatusCode? status, string body = "") : HttpMessageHandler
    {
        public string? Url { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }
        public string? ContentType { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Url = request.RequestUri!.ToString();
            Authorization = request.Headers.Authorization?.ToString();
            ContentType = request.Content?.Headers.ContentType?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            if (status is null) throw new HttpRequestException("down");
            return new HttpResponseMessage(status.Value) { Content = new StringContent(body) };
        }
    }
}
