using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuotesApi.Services;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

// IQuoteRepository whose GetPagedAsync behaviour is supplied by the test
// (block until cancelled, throw, ...). Other members are not used by these tests.
internal sealed class StubQuoteRepository(
    Func<CancellationToken, Task<(List<Quote> Items, int TotalCount)>> getPaged) : IQuoteRepository
{
    public Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(int page, int size, CancellationToken ct) =>
        getPaged(ct);

    public Task<Quote?> GetByIdAsync(int id, CancellationToken ct) => throw new NotSupportedException();
    public Task<Quote> AddAsync(Quote quote, CancellationToken ct) => throw new NotSupportedException();
    public Task UpdateAsync(Quote quote, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> DeleteAsync(int id, CancellationToken ct) => throw new NotSupportedException();
}

// Outermost middleware: records the final status code the server produced,
// which a cancelled client can never observe itself.
internal sealed class FinalStatusRecorder : IStartupFilter
{
    public TaskCompletionSource<int> Status { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (ctx, nextMiddleware) =>
        {
            try { await nextMiddleware(ctx); }
            finally { Status.TrySetResult(ctx.Response.StatusCode); }
        });
        next(app);
    };
}

internal sealed record LogEntry(LogLevel Level, string Category, string Message);

internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

    public void Dispose() { }

    private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new LogEntry(logLevel, category, formatter(state, exception)));
    }
}

// Options for tests that construct JwtFactory / RefreshTokenService directly (no host).
internal static class TestOptions
{
    public static IOptions<JwtOptions> Jwt() => Options.Create(new JwtOptions
    {
        SigningKey = "test-signing-key-at-least-32-characters!!",
        Issuer = "quotes-api",
        Audience = "quotes-client",
        AccessTokenLifetime = TimeSpan.FromMinutes(15)
    });

    public static IOptionsSnapshot<RefreshTokenOptions> Refresh(TimeSpan? lifetime = null)
    {
        var snapshot = Substitute.For<IOptionsSnapshot<RefreshTokenOptions>>();
        snapshot.Value.Returns(new RefreshTokenOptions { Lifetime = lifetime ?? TimeSpan.FromDays(7) });
        return snapshot;
    }
}
