using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Services;

public record TokenPair(
    [property: JsonPropertyName("access_token")]  string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")]    int ExpiresIn);

public sealed class TokenService(
    AppDbContext db,
    JwtFactory jwt,
    IClock clock,
    ILogger<TokenService> log)
{
    // Generate a cryptographically random 32-byte token and return it as hex.
    static string NewRaw() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    // Store only the hash — raw token never touches the database.
    static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    // Called on login: creates a new access + refresh token pair.
    // family is a new Guid — groups all tokens from this login session.
    public async Task<TokenPair> IssueAsync(int userId, Guid family, CancellationToken ct)
    {
        var raw = NewRaw();
        db.RefreshTokens.Add(new RefreshToken
        {
            Token     = Hash(raw),
            UserId    = userId,
            FamilyId  = family,
            ExpiresAt = clock.UtcNow.AddDays(7)
        });
        await db.SaveChangesAsync(ct);
        return new(jwt.Create(userId), raw, jwt.ExpiresInSeconds);
    }

    // Called on POST /api/auth/refresh.
    // Validates the token, issues a new pair, marks the old token as replaced.
    public async Task<TokenPair?> RefreshAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var now  = clock.UtcNow;

        var old = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == hash, ct);

        if (old is null) return null;

        // ReplacedByToken is set means this token was already used once.
        // Someone is presenting a stale token — reuse detected.
        if (old.ReplacedByToken is not null)
            return await RevokeFamily(old, ct);

        if (old.RevokedAt is not null || old.ExpiresAt <= now)
            return null;

        // Atomic claim: only one concurrent request can win this update.
        // If two requests race with the same token, only one proceeds.
        var nextRaw  = NewRaw();
        var nextHash = Hash(nextRaw);

        var claimed = await db.RefreshTokens
            .Where(t => t.Id == old.Id && t.RevokedAt == null && t.ReplacedByToken == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt,        now)
                .SetProperty(t => t.ReplacedByToken,  nextHash), ct);

        // Another request already claimed this token.
        if (claimed == 0) return null;

        db.RefreshTokens.Add(new RefreshToken
        {
            Token     = nextHash,
            UserId    = old.UserId,
            FamilyId  = old.FamilyId,
            ExpiresAt = now.AddDays(7)
        });
        await db.SaveChangesAsync(ct);

        return new(jwt.Create(old.UserId), nextRaw, jwt.ExpiresInSeconds);
    }

    // Called on POST /api/auth/logout.
    public Task LogoutAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var now  = clock.UtcNow;
        return db.RefreshTokens
            .Where(t => t.Token == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    // Reuse detected: revoke every token in this family and log a security event.
    async Task<TokenPair?> RevokeFamily(RefreshToken t, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await db.RefreshTokens
            .Where(x => x.FamilyId == t.FamilyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);

        log.LogWarning(
            "SECURITY: refresh token reuse detected. UserId={UserId} FamilyId={FamilyId}",
            t.UserId, t.FamilyId);

        return null;
    }
}
