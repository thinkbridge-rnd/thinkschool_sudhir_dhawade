using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuotesApi.Data;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Service-level test against real SQLite (ExecuteUpdate needs a relational provider).
// No HTTP: the behaviour under test is the atomic claim inside RotateAsync.
public sealed class RefreshTokenRaceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public RefreshTokenRaceTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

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

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        var jwt = new JwtFactory(
            Options.Create(new JwtOptions { Key = "race-test-key-must-be-at-least-32-chars!" }), clock);
        var service = new RefreshTokenService(db, jwt, clock, NullLogger<RefreshTokenService>.Instance);

        var family = Guid.NewGuid();
        var (_, raw) = await service.IssueAsync(userId: 7, family, CancellationToken.None);
        // The token the concurrent winner received (same family) — must stay usable.
        var (_, winnersRaw) = await service.IssueAsync(userId: 7, family, CancellationToken.None);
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
    private sealed class ConcurrentWinnerInterceptor : DbCommandInterceptor
    {
        public const string WinnerHash = "WINNER-HASH";
        private bool _armed;

        public bool Fired { get; private set; }

        public void Arm() => _armed = true;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (_armed && !Fired && command.CommandText.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                Fired = true;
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
            return result;
        }
    }
}
