using Microsoft.Extensions.Caching.Distributed;
using Polly;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Retry;

namespace QuotesApi.Extensions;

// Wraps the Redis cache so a slow or broken Redis can't hang requests. HybridCache uses this
// class as its IDistributedCache. Singleton: reads and writes share one circuit breaker.
public class ResilientRedisCache : IDistributedCache
{
    // The real Redis cache is registered under this key (see ServiceExtensions).
    public const string InnerCacheKey = "redis";

    private readonly IDistributedCache _inner;
    private readonly ResiliencePipeline _shared;
    private readonly ResiliencePipeline _reads;

    public ResilientRedisCache(
        [FromKeyedServices(InnerCacheKey)] IDistributedCache inner,
        ILogger<ResilientRedisCache> logger)
    {
        _inner = inner;

        // Order matters: Bulkhead (outer) -> CircuitBreaker -> Timeout (inner).
        // A full bulkhead says nothing about Redis, so the breaker must not see it.
        // A timeout does, so the breaker must count it.
        _shared = new ResiliencePipelineBuilder()
            .AddConcurrencyLimiter(permitLimit: 20, queueLimit: 0)
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                MinimumThroughput = 5,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = TimeSpan.FromSeconds(10),
                // A cancelled request is not a Redis failure.
                ShouldHandle = new PredicateBuilder()
                    .Handle<Exception>(ex => ex is not OperationCanceledException),
                OnOpened = args =>
                {
                    logger.LogError(
                        "Redis circuit OPENED for {BreakSeconds}s", args.BreakDuration.TotalSeconds);
                    return default;
                },
                OnHalfOpened = _ =>
                {
                    logger.LogWarning("Redis circuit HALF-OPEN");
                    return default;
                },
                OnClosed = _ =>
                {
                    logger.LogInformation("Redis circuit CLOSED");
                    return default;
                }
            })
            .AddTimeout(TimeSpan.FromSeconds(2))
            .Build();

        // Each attempt goes through the whole shared pipeline, so the breaker counts every one.
        _reads = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(200),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                // Breaker open, bulkhead full or caller gone: trying again can't help.
                ShouldHandle = new PredicateBuilder()
                    .Handle<Exception>(ex => ex is not (
                        BrokenCircuitException or
                        RateLimiterRejectedException or
                        OperationCanceledException)),
                OnRetry = args =>
                {
                    logger.LogWarning(
                        "Redis read retry {Attempt} after {DelayMs} ms. Outcome: {Outcome}",
                        args.AttemptNumber + 1,
                        args.RetryDelay.TotalMilliseconds,
                        args.Outcome.Exception?.GetType().Name);
                    return default;
                }
            })
            .AddPipeline(_shared)
            .Build();
    }

    // WaitAsync(ct) everywhere below: RedisCache ignores the token while it waits for Redis, so
    // without it the 2 s timeout would do nothing.
    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default) =>
        await _reads.ExecuteAsync(
            async ct => await _inner.GetAsync(key, ct).WaitAsync(ct), token);

    // Saves and clears are never retried. HybridCache clears a tag by saving a timestamp with
    // SetAsync, so an old clear that arrives late can overwrite a newer one and make stale data
    // look valid again. A timed-out call may also still reach Redis, and a retry would keep the
    // user's request waiting. A lost write only matters until the entry expires (1 min).
    public async Task SetAsync(
        string key, byte[] value, DistributedCacheEntryOptions options,
        CancellationToken token = default) =>
        await _shared.ExecuteAsync(
            async ct => await _inner.SetAsync(key, value, options, ct).WaitAsync(ct), token);

    public async Task RemoveAsync(string key, CancellationToken token = default) =>
        await _shared.ExecuteAsync(
            async ct => await _inner.RemoveAsync(key, ct).WaitAsync(ct), token);

    public async Task RefreshAsync(string key, CancellationToken token = default) =>
        await _shared.ExecuteAsync(
            async ct => await _inner.RefreshAsync(key, ct).WaitAsync(ct), token);

    // Required by the interface but NOT protected by the pipeline. HybridCache only uses the
    // async methods.
    public byte[]? Get(string key) => _inner.Get(key);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        _inner.Set(key, value, options);

    public void Remove(string key) => _inner.Remove(key);

    public void Refresh(string key) => _inner.Refresh(key);
}
