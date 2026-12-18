namespace QuotesApi.Models;

// One refresh token in the RefreshTokens table. See Services/RefreshTokenService.cs for the
// full flow (issue, rotate, reuse detection, revoke).
//
// Life of a token:
//   active   -> RevokedAt = null, ReplacedByToken = null, ExpiresAt in the future
//   rotated  -> RevokedAt set,    ReplacedByToken = hash of the token that replaced it
//   revoked  -> RevokedAt set,    ReplacedByToken = null (logout, or family revoked)
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }

    // SHA-256 hash of the token. The raw token is given to the client once and never stored,
    // so someone who reads the database can't use these values to log in.
    public string Token { get; set; } = string.Empty;

    // All tokens that come from one login share a FamilyId. When reuse is detected, every
    // token WHERE FamilyId = this one is revoked, ending that login session.
    public Guid FamilyId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    // When the token stopped being valid (used, logged out or revoked). Null = still active.
    public DateTimeOffset? RevokedAt { get; set; }

    // Hash of the token that replaced this one after a successful refresh.
    // If this is set, the token was already used. Presenting it again = reuse = likely theft.
    public string? ReplacedByToken { get; set; }
}
