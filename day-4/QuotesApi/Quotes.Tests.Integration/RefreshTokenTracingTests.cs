using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuotesApi.Data;
using QuotesApi.Observability;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Proves RotateAsync emits the "rotate-refresh-token" span with the right tags.
// Service-level against real SQLite (ExecuteUpdate needs a relational provider);
// a plain ActivityListener stands in for the OTel SDK, so no collector is involved.
public sealed class RefreshTokenTracingTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private readonly ActivityListener _listener;

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    public RefreshTokenTracingTests()
    {
        _connection.Open();
        _listener = new ActivityListener
        {
            ShouldListenTo  = source => source.Name == Telemetry.ServiceName,
            Sample          = (ref ActivityCreationOptions<ActivityContext> _) =>
                                  ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => _stopped.Enqueue(a),
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task RotateAsync_ValidToken_EmitsSpanTaggedRotatedWithUserId()
    {
        using var root = StartRoot();
        var service = await CreateServiceAsync();
        var (_, raw) = await service.IssueAsync(userId: 7, Guid.NewGuid(), CancellationToken.None);

        var result = await service.RotateAsync(raw, CancellationToken.None);

        result.Should().NotBeNull();
        var span = SingleRotateSpan(root);
        span.GetTagItem(Telemetry.UserIdTag).Should().Be(7);
        span.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.Rotated);
        AssertOnlyNonSensitiveTags(span, raw, result!.Value.RawRefresh);
    }

    [Fact]
    public async Task RotateAsync_ReplayedToken_EmitsSpanTaggedReuseDetected()
    {
        using var root = StartRoot();
        var service = await CreateServiceAsync();
        var (_, raw) = await service.IssueAsync(userId: 9, Guid.NewGuid(), CancellationToken.None);
        await service.RotateAsync(raw, CancellationToken.None);
        _stopped.Clear();

        var replay = await service.RotateAsync(raw, CancellationToken.None);

        replay.Should().BeNull();
        var span = SingleRotateSpan(root);
        span.GetTagItem(Telemetry.UserIdTag).Should().Be(9);
        span.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.ReuseDetected);
        AssertOnlyNonSensitiveTags(span, raw);
    }

    [Fact]
    public async Task RotateAsync_UnknownToken_EmitsSpanTaggedInvalidWithoutUserId()
    {
        using var root = StartRoot();
        var service = await CreateServiceAsync();

        var result = await service.RotateAsync("not-a-real-token", CancellationToken.None);

        result.Should().BeNull();
        var span = SingleRotateSpan(root);
        span.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.Invalid);
        span.GetTagItem(Telemetry.UserIdTag).Should().BeNull("no token row means no known user");
        AssertOnlyNonSensitiveTags(span, "not-a-real-token");
    }

    [Fact]
    public async Task RotateAsync_ExpiredToken_EmitsSpanTaggedInvalid()
    {
        using var root = StartRoot();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        var service = await CreateServiceAsync(clock);
        var (_, raw) = await service.IssueAsync(userId: 3, Guid.NewGuid(), CancellationToken.None);
        clock.UtcNow.Returns(Now.AddDays(10)); // past the 7-day expiry
        _stopped.Clear();

        (await service.RotateAsync(raw, CancellationToken.None)).Should().BeNull();

        var span = SingleRotateSpan(root);
        span.GetTagItem(Telemetry.UserIdTag).Should().Be(3);
        span.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.Invalid);
    }

    // Spans from other tests running in parallel also reach this process-wide listener,
    // so each test runs under its own root Activity and only looks at that trace.
    // (Started inside the test body: Activity.Current is AsyncLocal.)
    private static Activity StartRoot() => new Activity("test-root").Start();

    private Activity SingleRotateSpan(Activity root) =>
        _stopped.Where(a => a.TraceId == root.TraceId)
            .Should().ContainSingle(a => a.OperationName == Telemetry.RotateRefreshTokenSpan)
            .Subject;

    // Only user.id + outcome are allowed; no token (raw or hashed) or email may leak.
    private static void AssertOnlyNonSensitiveTags(Activity span, params string[] secrets)
    {
        span.TagObjects.Select(t => t.Key).Should()
            .BeSubsetOf(new[] { Telemetry.UserIdTag, Telemetry.RefreshOutcomeTag });
        foreach (var value in span.TagObjects.Select(t => t.Value?.ToString() ?? ""))
            foreach (var secret in secrets)
                value.Should().NotContain(secret);
    }

    private async Task<RefreshTokenService> CreateServiceAsync(IClock? clock = null)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection).Options);
        await db.Database.EnsureCreatedAsync();

        if (clock is null)
        {
            clock = Substitute.For<IClock>();
            clock.UtcNow.Returns(Now);
        }
        var jwt = new JwtFactory(
            Options.Create(new JwtOptions { Key = "tracing-test-key-must-be-at-least-32-chars!" }), clock);
        var service = new RefreshTokenService(db, jwt, clock, NullLogger<RefreshTokenService>.Instance);
        _stopped.Clear(); // ignore anything emitted during setup
        return service;
    }
}
