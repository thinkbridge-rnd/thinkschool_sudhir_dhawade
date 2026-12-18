using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using QuotesApi.Data;
using QuotesApi.Observability;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Proves RotateAsync emits the "rotate-refresh-token" span with the right tags.
// Why it matters: in production, refresh problems (users suddenly logged out, token theft)
// are investigated through these spans. Each span must say which user it was and what
// happened (rotated / reuse detected / invalid). It must NEVER contain the token itself,
// because traces are stored and read by many people.
//
// Service-level against real SQLite (ExecuteUpdate needs a relational provider);
// a plain ActivityListener stands in for the OTel SDK, so no collector is involved.
// In .NET a span is an "Activity". An ActivityListener is the built-in way to receive
// Activities from an ActivitySource; this one collects every finished span in _stopped.
public sealed class RefreshTokenTracingTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private readonly ActivityListener _listener;

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    // xUnit creates a new instance for every test: fresh database and fresh listener each time.
    public RefreshTokenTracingTests()
    {
        _connection.Open();
        _listener = new ActivityListener
        {
            // Only listen to the app's own ActivitySource.
            ShouldListenTo  = source => source.Name == Telemetry.ServiceName,
            // Record every span. Without a Sample callback, no Activity would be created at all.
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

    // Normal refresh: the span is tagged outcome "rotated" with the user id (7), and carries
    // no token value (neither the old nor the new one).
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

    // Possible theft: a token that was already used is sent again. The span must be tagged
    // "reuse-detected" with the user id, so security alerts can find it.
    // Arrange: issue a token and use it once. Act: use it a second time.
    [Fact]
    public async Task RotateAsync_ReplayedToken_EmitsSpanTaggedReuseDetected()
    {
        using var root = StartRoot();
        var service = await CreateServiceAsync();
        var (_, raw) = await service.IssueAsync(userId: 9, Guid.NewGuid(), CancellationToken.None);
        await service.RotateAsync(raw, CancellationToken.None);
        // Forget the first rotation's span; only the replay's span matters.
        _stopped.Clear();

        var replay = await service.RotateAsync(raw, CancellationToken.None);

        replay.Should().BeNull();
        var span = SingleRotateSpan(root);
        span.GetTagItem(Telemetry.UserIdTag).Should().Be(9);
        span.GetTagItem(Telemetry.RefreshOutcomeTag).Should().Be(Telemetry.RefreshOutcome.ReuseDetected);
        AssertOnlyNonSensitiveTags(span, raw);
    }

    // A token the database has never seen: outcome "invalid" and no user id, because
    // there is no row to tell which user it belonged to.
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

    // An expired token is refused with outcome "invalid", but the user id is still known
    // from the row. Uses a fake clock: issue at Now, then move the clock 10 days forward.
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
    // (Started inside the test body: Activity.Current is AsyncLocal, i.e. it follows the
    // test's own async flow, so spans created by RotateAsync become its children.)
    private static Activity StartRoot() => new Activity("test-root").Start();

    // Exactly one rotate span must exist in this test's trace.
    private Activity SingleRotateSpan(Activity root) =>
        _stopped.Where(a => a.TraceId == root.TraceId)
            .Should().ContainSingle(a => a.OperationName == Telemetry.RotateRefreshTokenSpan)
            .Subject;

    // Only user.id + outcome are allowed; no token (raw or hashed) or email may leak.
    // Checks both the tag names (allow-list) and that no tag value contains a secret.
    private static void AssertOnlyNonSensitiveTags(Activity span, params string[] secrets)
    {
        span.TagObjects.Select(t => t.Key).Should()
            .BeSubsetOf(new[] { Telemetry.UserIdTag, Telemetry.RefreshOutcomeTag });
        foreach (var value in span.TagObjects.Select(t => t.Value?.ToString() ?? ""))
            foreach (var secret in secrets)
                value.Should().NotContain(secret);
    }

    // Builds a RefreshTokenService by hand (no app host) on the test's SQLite database,
    // with a fake clock fixed at Now unless the test passes its own.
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
        var jwt = new JwtFactory(TestOptions.Jwt(), clock);
        var service = new RefreshTokenService(
            db, jwt, clock, TestOptions.Refresh(), NullLogger<RefreshTokenService>.Instance);
        _stopped.Clear(); // ignore anything emitted during setup
        return service;
    }
}
