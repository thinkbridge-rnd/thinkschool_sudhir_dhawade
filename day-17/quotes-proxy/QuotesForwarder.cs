using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace QuotesProxy;

public sealed record ProxyOptions(string Scope);

/// <summary>Sends a browser request on to quotes-api with the right token.</summary>
public sealed class QuotesForwarder(
    HttpClient http, TokenCredential credential, ProxyOptions options, ILogger<QuotesForwarder> logger)
{
    /// <summary>The user's own token. SWA can overwrite Authorization, so it travels in this header.</summary>
    public const string UserTokenHeader = "X-User-Authorization";

    /// <summary>Reads: the proxy's managed identity calls the API.</summary>
    public async Task<IActionResult> ReadAsync(HttpRequest request, string path, CancellationToken ct)
    {
        AccessToken token;
        try
        {
            token = await credential.GetTokenAsync(new TokenRequestContext([options.Scope]), ct);
        }
        catch (AuthenticationFailedException ex)
        {
            logger.LogError(ex, "Could not get a managed-identity token for {Scope}", options.Scope);
            return BadGateway();
        }

        using var message = new HttpRequestMessage(HttpMethod.Get, path + request.QueryString);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return await SendAsync(message, isRead: true, ct);
    }

    /// <summary>Login and create: the user's token (if any) is passed on, never the managed identity's.</summary>
    public async Task<IActionResult> PostAsync(
        HttpRequest request, string path, bool forwardUser, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StreamContent(request.Body),
        };
        if (MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType))
            message.Content.Headers.ContentType = contentType;

        if (forwardUser &&
            AuthenticationHeaderValue.TryParse(request.Headers[UserTokenHeader], out var user))
            message.Headers.Authorization = user;

        return await SendAsync(message, isRead: false, ct);
    }

    private async Task<IActionResult> SendAsync(HttpRequestMessage message, bool isRead, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(message, ct);
            var status = (int)response.StatusCode;

            // On a read the caller is this proxy, so 401/403 means OUR identity is misconfigured.
            // Passing it on would tell the visitor "You are not logged in", which is wrong.
            if (isRead && (status is 401 or 403))
            {
                logger.LogError("quotes-api refused the managed identity: {Status}", status);
                return BadGateway();
            }

            return new ContentResult
            {
                StatusCode = status,
                Content = await response.Content.ReadAsStringAsync(ct),
                ContentType = response.Content.Headers.ContentType?.ToString(),
            };
        }
        catch (Exception ex) when (
            ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogError(ex, "quotes-api did not answer {Path}", message.RequestUri);
            return BadGateway();
        }
    }

    private static ObjectResult BadGateway() =>
        new(new ProblemDetails { Status = 502, Title = "The quotes service is unavailable." })
        {
            StatusCode = StatusCodes.Status502BadGateway,
        };
}
