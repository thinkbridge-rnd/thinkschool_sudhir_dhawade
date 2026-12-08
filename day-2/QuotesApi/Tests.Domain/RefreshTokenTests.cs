using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuotesApi.Data;
using QuotesApi.Services;

namespace Tests.Domain;

public class RefreshTokenTests
{
    // Helper: creates an in-memory SQLite database and returns a fresh AppDbContext.
    static async Task<AppDbContext> CreateDbAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(conn)
                .Options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_entire_family()
    {
        // Arrange
        await using var db = await CreateDbAsync();
        var clock   = new FakeClock(DateTimeOffset.UtcNow);
        var jwt     = new JwtFactory(Options.Create(new JwtOptions { Key = new string('k', 32) }), clock);
        var service = new TokenService(db, jwt, clock, NullLogger<TokenService>.Instance);

        // Step 1: login — get token A
        var pairA = await service.IssueAsync(userId: 1, Guid.NewGuid(), default);

        // Step 2: refresh with A — get token B (A is now replaced)
        var pairB = await service.RefreshAsync(pairA.RefreshToken, default);
        Assert.NotNull(pairB);

        // Step 3: attacker reuses A — reuse detected, family revoked
        var reuseResult = await service.RefreshAsync(pairA.RefreshToken, default);
        Assert.Null(reuseResult); // attacker gets nothing

        // Step 4: legitimate user tries B — also revoked (whole family is dead)
        var afterRevoke = await service.RefreshAsync(pairB!.RefreshToken, default);
        Assert.Null(afterRevoke); // user must re-login

        // Step 5: every token in the family is revoked
        Assert.True(await db.RefreshTokens.AllAsync(t => t.RevokedAt != null));
    }
}
