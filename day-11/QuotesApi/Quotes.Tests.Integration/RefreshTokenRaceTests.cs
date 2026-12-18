using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using QuotesApi.Data;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// The real-world problem: a browser often has two tabs open, and both notice the access
// token expired at the same moment. Both send the SAME refresh token at once. Only one
// request may win and get new tokens; the other must lose cleanly:
// - it gets nothing (no second token pair is issued from one refresh token), and
// - it must NOT be treated as token theft ("reuse"), which would revoke the whole token
//   family and log the user out of every tab.
// RefreshTokenService.RotateAsync handles this with an atomic claim: an UPDATE that only
// succeeds if the token is still unused.
//
// Service-level test against real SQLite (ExecuteUpdate needs a relational provider; EF's
// in-memory provider cannot run it). No HTTP: the behaviour under test is the atomic claim
// inside RotateAsync. "DataSource=:memory:" is a private in-memory SQLite database that
// lives as long as _connection stays open.
public sealed class RefreshTokenRaceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    // xUnit creates a new instance of the class for every test, so each test gets a fresh database.
    public RefreshTokenRaceTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    // A real race is hard to reproduce on demand, so the test forces it: an EF interceptor
    // (below) plays the "other tab" and claims the token exactly between RotateAsync's
    // read and its UPDATE. Then: RotateAsync returns null, no new token row is added, the
    // winner's claim is not overwritten, the family is not revoked, and the winner's own
    // new token still works.
    [Fact]
    public async Task RotateAsync_ConcurrentRequestClaimsTokenFirst_ReturnsNullAndIssuesNothing()
    {
        // Arrange
        var competitor = new ConcurrentWinnerInterceptor();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(competitor)
            .Options);
        await db.Database.EnsureCreatedAsync();

        // Fake clock: a fixed "now" so token expiry times are predictable.
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        var jwt = new JwtFactory(TestOptions.Jwt(), clock);
        var service = new RefreshTokenService(
            db, jwt, clock, TestOptions.Refresh(), NullLogger<RefreshTokenService>.Instance);

        var family = Guid.NewGuid();
        var (_, raw) = await service.IssueAsync(userId: 7, family, CancellationToken.None);
        // The token the concurrent winner received (same family); it must stay usable.
        var (_, winnersRaw) = await service.IssueAsync(userId: 7, family, CancellationToken.None);
        // Forget tracked entities so RotateAsync reads fresh rows from the database.
        db.ChangeTracker.Clear();

        // The competitor commits its claim between our SELECT and our UPDATE.
        competitor.Arm();

        // Act
        var result = await service.RotateAsync(raw, CancellationToken.None);

        // Assert
        competitor.Fired.Should().BeTrue("the test must actually exercise the race window");
        result.Should().BeNull();

        var tokens = await db.RefreshTokens.AsNoTracking().ToListAsync();
        tokens.Should().HaveCount(2, "the losing request must not issue a second refresh token");
        tokens.Should().ContainSingle(t => t.ReplacedByToken == ConcurrentWinnerInterceptor.WinnerHash,
            "the loser must not overwrite the winner's claim");
        tokens.Where(t => t.ReplacedByToken is null).Should().ContainSingle()
            .Which.RevokedAt.Should().BeNull("losing a race is not reuse — the family must not be revoked");

        (await service.RotateAsync(winnersRaw, CancellationToken.None)).Should().NotBeNull();
    }

    // Simulates another request winning the race: just before RotateAsync's claiming
    // UPDATE runs, mark the token as already rotated (exactly what the winner's UPDATE does).
    // A DbCommandInterceptor is an EF Core hook that runs before every SQL command EF sends,
    // which lets the test slip its own SQL in at the exact moment it needs.
    private sealed class ConcurrentWinnerInterceptor : DbCommandInterceptor
    {
        public const string WinnerHash = "WINNER-HASH";
        private bool _armed;

        // True once the simulated winner has run, so the test can prove the race happened.
        public bool Fired { get; private set; }

        // Setup also sends UPDATE-like commands, so stay inactive until the test arms it.
        public void Arm() => _armed = true;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // Fire once, on the first UPDATE after arming (RotateAsync's claim).
            if (_armed && !Fired && command.CommandText.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                Fired = true;
                // Mark the first token (the one being rotated) as already claimed by the winner.
                await using var winner = command.Connection!.CreateCommand();
                winner.CommandText =
                    """
                    UPDATE "RefreshTokens"
                    SET "RevokedAt" = '2026-12-10 08:59:59+00:00', "ReplacedByToken" = $winner
                    WHERE "Id" = (SELECT MIN("Id") FROM "RefreshTokens")
                    """;
                var p = winner.CreateParameter();
                p.ParameterName = "$winner";
                p.Value = WinnerHash;
                winner.Parameters.Add(p);
                await winner.ExecuteNonQueryAsync(cancellationToken);
            }
            // Let RotateAsync's own UPDATE run normally; it should now match 0 rows.
            return result;
        }
    }
}
