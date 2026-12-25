using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace QuotesProxy;

// Only these four routes exist: anything else under /api is a 404 and never reaches quotes-api.
// Anonymous = no function key. Linking to the Static Web App blocks direct calls instead.
public sealed class QuotesFunctions(QuotesForwarder forwarder)
{
    [Function("ListQuotes")]
    public Task<IActionResult> List(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "quotes")] HttpRequest req,
        CancellationToken ct) => forwarder.ReadAsync(req, "/api/quotes", ct);

    [Function("GetQuote")]
    public Task<IActionResult> Get(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "quotes/{id:int}")] HttpRequest req,
        int id, CancellationToken ct) => forwarder.ReadAsync(req, $"/api/quotes/{id}", ct);

    [Function("CreateQuote")]
    public Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "quotes")] HttpRequest req,
        CancellationToken ct) => forwarder.PostAsync(req, "/api/quotes", forwardUser: true, ct);

    [Function("Login")]
    public Task<IActionResult> Login(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "auth/login")] HttpRequest req,
        CancellationToken ct) => forwarder.PostAsync(req, "/api/auth/login", forwardUser: false, ct);
}
