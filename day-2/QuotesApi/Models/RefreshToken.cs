namespace QuotesApi.Models;

public class RefreshToken
{
    public int Id { get; set; }

    // Stored as SHA-256 hash — raw token is never persisted.
    public string Token { get; set; } = string.Empty;

    public int UserId { get; set; }

    // All tokens from one login share a FamilyId.
    // Reuse detection revokes every token WHERE FamilyId = this.
    public Guid FamilyId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    // Hash of the token that replaced this one after a successful refresh.
    // If this is set, the token is already used. Presenting it again = reuse.
    public string? ReplacedByToken { get; set; }
}
