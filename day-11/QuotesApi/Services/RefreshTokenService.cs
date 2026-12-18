using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Observability;

namespace QuotesApi.Services;

// Creates, rotates and revokes refresh tokens (used by the /api/auth endpoints).
//
// How refresh tokens work here:
//   - A refresh token is a long random string. The client gets the raw value; the database
//     stores only its SHA-256 hash. If the database leaks, the hashes can't be used to log in.
//   - Each token can be used ONCE. Using it ("rotation") marks it as replaced and hands out a
//     new one. All tokens of one login share a FamilyId.
//   - If a token that was already used shows up again, an attacker probably copied it. The
//     whole family is revoked, so both the attacker and the real user must log in again.
//
// Why IOptionsSnapshot for RefreshTokenOptions: it re-reads the settings for every request,
// so a changed Lifetime takes effect without a restart. That is safe here because tokens
// already in the database keep the ExpiresAt they were created with.
// JwtOptions, on the other hand, is read only once at startup (IOptions): the code that signs
// tokens (JwtFactory) and the code that validates them must always use the same key.
public sealed class RefreshTokenService(
    AppDbContext db,
    JwtFactory jwt,
    IClock clock,
    IOptionsSnapshot<RefreshTokenOptions> refreshOptions,
    ILogger<RefreshTokenService> log)
{
    // How long a refresh token stays valid (RefreshToken:Lifetime, default 7 days).
    public TimeSpan Lifetime => refreshOptions.Value.Lifetime;

    // 32 random bytes from a cryptographically secure generator, written as 64 hex
    // characters. Impossible to guess.
    static string NewRaw() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    // The value stored in the database. Lookups hash the incoming token and compare hashes.
    static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    // Called on login: stores a new refresh token (its hash) and returns an access token
    // plus the raw refresh token for the client.
    // family = the id that groups every token of this login session.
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

    // Called on POST /api/auth/refresh: swaps a valid refresh token for a new pair.
    // Returns the new pair on success. Returns null (-> 401) when the token is unknown,
    // expired, revoked, already used (reuse: the family is revoked too), or when another
    // request using the same token at the same moment won.
    public async Task<(string AccessToken, string RawRefresh)?> RotateAsync(
        string raw, CancellationToken ct)
    {
        // Custom tracing span. Automatic tracing already shows each SQL statement, but not
        // that they belong to ONE rotation or how it ended. The outcome tag
        // (rotated / reuse-detected / invalid) answers that.
        // Only safe values are attached: never the token or its hash.
        using var activity = Telemetry.Source.StartActivity(Telemetry.RotateRefreshTokenSpan);

        var hash = Hash(raw);
        var now  = clock.UtcNow;

        // AsNoTracking: we only read here. The actual change is done by the atomic
        // UPDATE further down, not by EF change tracking.
        var old = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Token == hash, ct);

        // Unknown token.
        if (old is null)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        activity?.SetTag(Telemetry.UserIdTag, old.UserId);

        // ReplacedByToken is set only after a successful rotation. So if it's set, this token
        // was ALREADY used once and is now being used again: likely stolen. Revoke the whole
        // family and log a security warning.
        if (old.ReplacedByToken is not null)
        {
            await RevokeFamilyAsync(old, now, ct);
            log.LogWarning(
                "SECURITY: refresh token reuse detected. UserId={UserId} FamilyId={FamilyId}",
                old.UserId, old.FamilyId);
            return Outcome(activity, Telemetry.RefreshOutcome.ReuseDetected);
        }

        // Logged out (revoked) or too old.
        if (old.RevokedAt is not null || old.ExpiresAt <= now)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        var nextRaw  = NewRaw();
        var nextHash = Hash(nextRaw);

        // Race protection. Suppose the client sends the same token twice at the same moment
        // (e.g. two browser tabs). Both requests passed the checks above. Only ONE may win.
        // This UPDATE runs as a single SQL statement and only changes the row if it is still
        // unused (RevokedAt and ReplacedByToken still null). The database guarantees that only
        // one of the two statements can match: the winner gets 1 row changed, the loser 0.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == old.Id && t.RevokedAt == null && t.ReplacedByToken == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt,       now)
                .SetProperty(t => t.ReplacedByToken, nextHash), ct);

        // We lost the race: the other request already rotated this token.
        if (claimed == 0)
            return Outcome(activity, Telemetry.RefreshOutcome.Invalid);

        // Store the new token in the same family.
        // Note: this save is separate from the UPDATE above (no transaction). If it fails,
        // the old token is already used up, and the client's retry with it is treated as reuse.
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

    // Small helper: record why a rotation failed on the tracing span, then return null.
    private static (string, string)? Outcome(Activity? activity, string outcome)
    {
        activity?.SetTag(Telemetry.RefreshOutcomeTag, outcome);
        return null;
    }

    // Called on POST /api/auth/logout: marks this one token as revoked.
    // ExecuteUpdateAsync sends a single UPDATE statement without loading the row first.
    // An unknown or already-revoked token simply updates 0 rows (no error).
    public Task RevokeAsync(string raw, CancellationToken ct)
    {
        var hash = Hash(raw);
        var now  = clock.UtcNow;
        return db.RefreshTokens
            .Where(t => t.Token == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    // Revokes every still-active token of the same login session (family).
    private Task RevokeFamilyAsync(RefreshToken t, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(x => x.FamilyId == t.FamilyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
}
