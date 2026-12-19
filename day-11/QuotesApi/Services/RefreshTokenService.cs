using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Observability;

namespace QuotesApi.Services;

// The database stores only the SHA-256 hash of each refresh token.
// IOptionsSnapshot: a changed Lifetime applies without a restart (stored tokens keep their
// ExpiresAt). JwtOptions stays IOptions because signer and validator must share one key.
public sealed class RefreshTokenService(
    AppDbContext db,
    JwtFactory jwt,
    IClock clock,
    IOptionsSnapshot<RefreshTokenOptions> refreshOptions,
    ILogger<RefreshTokenService> log)
{
    public TimeSpan Lifetime => refreshOptions.Value.Lifetime;

    static string NewRaw() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    public async Task<(string AccessToken, string RawRefresh)> IssueAsync(
        int userId, Guid family, CancellationToken ct)
    {
        var raw = NewRaw();
        db.RefreshTokens.Add(new RefreshToken
        {
            Token     = Hash(raw),
            UserId    = userId,
            FamilyId  = family,
            ExpiresAt = clock.UtcNow + Lifetime
        });
        await db.SaveChangesAsync(ct);
        return (jwt.Create(userId), raw);
    }

    // Returns null (-> 401) when the token is unknown, expired, revoked, already used (reuse:
    // the whole family is revoked too), or lost a race with a concurrent request.
    public async Task<(string AccessToken, string RawRefresh)?> RotateAsync(
        string raw, CancellationToken ct)
    {
        // Only safe tags: never the token or its hash.
        using var activity = Telemetry.Source.StartActivity(Telemetry.RotateRefreshTokenSpan);

        var hash = Hash(raw);
        var now  = clock.UtcNow;

        // No tracking: the write is the atomic UPDATE below.
        var old = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == hash, ct);

        if (old is null)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        activity?.SetTag(Telemetry.UserIdTag, old.UserId);

        // Already rotated once and presented again: likely stolen, so revoke the whole family.
        if (old.ReplacedByToken is not null)
        {
            await RevokeFamilyAsync(old, now, ct);
            log.LogWarning(
                "SECURITY: refresh token reuse detected. UserId={UserId} FamilyId={FamilyId}",
                old.UserId, old.FamilyId);
            return Outcome(activity, Telemetry.RefreshOutcome.ReuseDetected);
        }

        if (old.RevokedAt is not null || old.ExpiresAt <= now)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        var nextRaw  = NewRaw();
        var nextHash = Hash(nextRaw);

        // Atomic claim: of two concurrent requests with the same token only one can match
        // (winner updates 1 row, loser 0).
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == old.Id && t.RevokedAt == null && t.ReplacedByToken == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt,       now)
                .SetProperty(t => t.ReplacedByToken, nextHash), ct);

        // Lost the race to a concurrent request.
        if (claimed == 0)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        // Not in a transaction with the UPDATE: if this save fails, the old token is used up
        // and the client's retry is treated as reuse.
        db.RefreshTokens.Add(new RefreshToken
        {
            Token     = nextHash,
            UserId    = old.UserId,
            FamilyId  = old.FamilyId,
            ExpiresAt = now + Lifetime
        });
        await db.SaveChangesAsync(ct);

        activity?.SetTag(Telemetry.RefreshOutcomeTag, Telemetry.RefreshOutcome.Rotated);
        return (jwt.Create(old.UserId), nextRaw);
    }

    private static (string, string)? Outcome(Activity? activity, string outcome)
    {
        activity?.SetTag(Telemetry.RefreshOutcomeTag, outcome);
        return null;
    }

    // An unknown or already-revoked token simply updates 0 rows (no error).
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
