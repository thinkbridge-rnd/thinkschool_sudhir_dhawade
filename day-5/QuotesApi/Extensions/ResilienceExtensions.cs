using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Extensions;

public static class ResilienceExtensions
{
    // Named HttpClient used ONLY as the Entra JwtBearer backchannel
    // (OIDC metadata + JWKS downloads). Our only outbound HTTP.
    public const string EntraMetadataClient = "entra-metadata";

    // baseDelay: first retry delay (default 500ms). Tests pass a few ms to stay fast.
    public static IHttpClientBuilder AddEntraMetadataHttpClient(
        this IServiceCollection services, TimeSpan? baseDelay = null)
    {
        var builder = services.AddHttpClient(EntraMetadataClient);

        // Order matters: strategies are added outermost first. Each wraps the ones after it.
        //   Timeout (outer) -> Retry -> CircuitBreaker (inner) -> HTTP call
        // - Timeout outermost caps the WHOLE operation, retries and backoff delays included,
        //   so a token validation never waits on Entra for more than 10s.
        // - Retry outside the breaker: every attempt is counted by the breaker, and once it
        //   opens, retries fail fast with BrokenCircuitException instead of hitting Entra.
        builder.AddResilienceHandler("default", (pipeline, context) =>
        {
            var logger = context.ServiceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(ResilienceExtensions).FullName!);

            // 10s total budget: discovery/JWKS are tiny documents; anything slower means
            // Entra (or the network) is unhealthy and the request should fail rather than hang.
            pipeline.AddTimeout(TimeSpan.FromSeconds(10));

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                // 3 retries = 4 attempts max. HttpRetryStrategyOptions already handles
                // transient failures only: 408, 429, 5xx, HttpRequestException, timeouts.
                MaxRetryAttempts = 3,
                // ~0.5s, 1s, 2s: gives a briefly unhealthy endpoint time to recover.
                BackoffType = DelayBackoffType.Exponential,
                // Randomises delays so many instances don't retry in lockstep against Entra.
                UseJitter = true,
                Delay = baseDelay ?? TimeSpan.FromMilliseconds(500),
                OnRetry = args =>
                {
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
                // Open when at least half of the calls in the window failed...
                FailureRatio = 0.5,
                // ...measured over the last 30s...
                SamplingDuration = TimeSpan.FromSeconds(30),
                // ...but only once there are 5+ calls, so 1 failure out of 1 doesn't trip it.
                MinimumThroughput = 5,
                // Stay open 15s (fail fast, give Entra room), then let a trial call through.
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
