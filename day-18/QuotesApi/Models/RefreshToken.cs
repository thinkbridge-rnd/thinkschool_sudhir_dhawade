namespace QuotesApi.Models;

// Rotated: RevokedAt and ReplacedByToken set. Revoked (logout or family): only RevokedAt.
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }

    // SHA-256 hash; the raw token is never stored.
    public string Token { get; set; } = string.Empty;

    public Guid FamilyId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    // Set = already used; presenting it again means reuse (likely theft).
    public string? ReplacedByToken { get; set; }
}
