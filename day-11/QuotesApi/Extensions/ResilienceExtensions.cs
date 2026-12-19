using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Extensions;

// Resilience pipeline for downloading Entra's signing keys, so token checks can't hang
// when Entra is slow or down.
public static class ResilienceExtensions
{
    // Plugged into the Entra JwtBearer scheme as its Backchannel (see ServiceExtensions).
    public const string EntraMetadataClient = "entra-metadata";

    // baseDelay: tests pass a few milliseconds so retries don't slow them down.
    public static IHttpClientBuilder AddEntraMetadataHttpClient(
        this IServiceCollection services, TimeSpan? baseDelay = null)
    {
        var builder = services.AddHttpClient(EntraMetadataClient);

        // Order matters: Timeout (outer) -> Retry -> CircuitBreaker (inner).
        // The timeout covers all retries; the breaker counts every attempt, and once it is
        // open the remaining retries fail instantly.
        builder.AddResilienceHandler("default", (pipeline, context) =>
        {
            var logger = context.ServiceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(ResilienceExtensions).FullName!);

            pipeline.AddTimeout(TimeSpan.FromSeconds(10));

            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                // Only transient failures are retried (408, 429, 5xx, network errors).
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                // Jitter, so many instances don't all retry at the same moment.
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
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 5,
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
