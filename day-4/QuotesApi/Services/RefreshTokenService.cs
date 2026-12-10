using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Services;

public sealed class RefreshTokenService(
    AppDbContext db,
    JwtFactory jwt,
    IClock clock,
    ILogger<RefreshTokenService> log)
{
    static string NewRaw() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    // Called on login: creates a new access + refresh token pair.
    // family groups all tokens from this login session for family-wide revocation.
    public async Task<(string AccessToken, string RawRefresh)> IssueAsync(
        int userId, Guid family, CancellationToken ct)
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
        return (jwt.Create(userId), raw);
    }

    // Validates, rotates, and detects reuse.
    // Returns new pair on success, null on invalid/expired, throws on reuse.
    public async Task<(string AccessToken, string RawRefresh)?> RotateAsync(
        string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var now  = clock.UtcNow;

        var old = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == hash, ct);

        if (old is null) return null;

        // ReplacedByToken set means this token was already used once — reuse detected.
        if (old.ReplacedByToken is not null)
        {
            await RevokeFamilyAsync(old, now, ct);
            log.LogWarning(
                "SECURITY: refresh token reuse detected. UserId={UserId} FamilyId={FamilyId}",
                old.UserId, old.FamilyId);
            return null;
        }

        if (old.RevokedAt is not null || old.ExpiresAt <= now)
            return null;

        // Atomic claim: only one concurrent request can win this update.
        var nextRaw  = NewRaw();
        var nextHash = Hash(nextRaw);

        var claimed = await db.RefreshTokens
            .Where(t => t.Id == old.Id && t.RevokedAt == null && t.ReplacedByToken == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt,       now)
                .SetProperty(t => t.ReplacedByToken, nextHash), ct);

        // Another concurrent request already claimed this token.
        if (claimed == 0) return null;

        db.RefreshTokens.Add(new RefreshToken
        {
            Token     = nextHash,
            UserId    = old.UserId,
            FamilyId  = old.FamilyId,
            ExpiresAt = now.AddDays(7)
        });
        await db.SaveChangesAsync(ct);

        return (jwt.Create(old.UserId), nextRaw);
    }

    // Called on POST /api/auth/logout.
    public Task RevokeAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var now  = clock.UtcNow;
        return db.RefreshTokens
            .Where(t => t.Token == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private Task RevokeFamilyAsync(RefreshToken t, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(x => x.FamilyId == t.FamilyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
}
