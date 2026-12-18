using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Extensions;

// Problem: to check an Entra (Azure AD) token, the app must download Entra's public signing
// keys over HTTP. Networks fail. If that call hangs, every request with an Entra token
// hangs too. If Entra is down, thousands of requests hammering it make things worse.
//
// Solution: a named HttpClient wrapped in a "resilience pipeline" (library: Polly) with
// three safety layers:
//   Timeout        - give up after 10 seconds in total.
//   Retry          - try again (up to 3 times) after short, growing pauses, because
//                    many network errors disappear on their own within a second.
//   CircuitBreaker - if most recent calls failed, stop calling Entra for 15 seconds and
//                    fail immediately instead ("open circuit"), then try one call again.
public static class ResilienceExtensions
{
    // Name of the HttpClient. ServiceExtensions plugs this client into the Entra
    // JwtBearer scheme as its "Backchannel" (the client it uses to fetch keys).
    // It is the app's only outgoing HTTP call.
    public const string EntraMetadataClient = "entra-metadata";

    // baseDelay: pause before the first retry (default 500 ms). Tests pass a few
    // milliseconds so they don't have to wait.
    public static IHttpClientBuilder AddEntraMetadataHttpClient(
        this IServiceCollection services, TimeSpan? baseDelay = null)
    {
        var builder = services.AddHttpClient(EntraMetadataClient);

        // The ORDER of the layers matters. Each one wraps the ones added after it:
        //   Timeout (outer) -> Retry -> CircuitBreaker (inner) -> the real HTTP call
        // - Timeout is outermost, so its 10 s covers the WHOLE operation, all retries and
        //   pauses included. A token check never waits on Entra for more than 10 s.
        // - Retry sits outside the breaker, so every attempt is counted by the breaker. Once
        //   the breaker opens, the remaining retries fail instantly
        //   (BrokenCircuitException) instead of calling Entra.
        builder.AddResilienceHandler("default", (pipeline, context) =>
        {
            var logger = context.ServiceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(ResilienceExtensions).FullName!);

            // 10 s total. The key documents are tiny; if it takes longer, Entra or the
            // network is unhealthy and the request should fail rather than hang.
            pipeline.AddTimeout(TimeSpan.FromSeconds(10));

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                // 3 retries = at most 4 attempts. Only temporary failures are retried:
                // HTTP 408, 429, 5xx, connection errors and timeouts. A 404 is not retried,
                // because trying again won't fix it.
                MaxRetryAttempts = 3,
                // Pauses grow: about 0.5 s, 1 s, 2 s. Gives a struggling server time to recover.
                BackoffType = DelayBackoffType.Exponential,
                // Adds a little randomness to each pause, so many app instances don't all
                // retry at the exact same moment and overload Entra again.
                UseJitter = true,
                Delay = baseDelay ?? TimeSpan.FromMilliseconds(500),
                OnRetry = args =>
                {
                    // Log what went wrong: the exception type, or the HTTP status code.
                    var outcome = args.Outcome.Exception?.GetType().Name
                        ?? $"HTTP {(int?)args.Outcome.Result?.StatusCode}";
                    logger.LogWarning(
                        "Entra metadata request retry {Attempt} after {DelayMs} ms. Outcome: {Outcome}",
                        args.AttemptNumber + 1, args.RetryDelay.TotalMilliseconds, outcome);
                    return default;
                }
            });

            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                // "Open" (stop calling) when at least half of the calls failed...
                FailureRatio = 0.5,
                // ...during the last 30 seconds...
                SamplingDuration = TimeSpan.FromSeconds(30),
                // ...but only if there were at least 5 calls, so 1 failure out of 1 call
                // doesn't trip it.
                MinimumThroughput = 5,
                // Stay open for 15 s (fail fast, give Entra room), then let one test call
                // through. If it succeeds, the circuit "closes" and calls flow normally again.
                BreakDuration = TimeSpan.FromSeconds(15),
                OnOpened = args =>
                {
                    logger.LogError(
                        "Entra metadata circuit OPENED for {BreakSeconds}s",
                        args.BreakDuration.TotalSeconds);
                    return default;
                },
                OnClosed = _ =>
                {
                    logger.LogInformation("Entra metadata circuit CLOSED");
                    return default;
                }
            });
        });

        return builder;
    }
}
