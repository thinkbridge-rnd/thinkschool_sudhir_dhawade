using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Services;

// Validated at startup. SigningKey is never committed (see docs/DESIGN-NOTES.md).
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    // HMAC-SHA256 needs at least 256 bits (32 bytes).
    [Required, MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    // The Range only means "> 0"; the upper bound is TimeSpan.MaxValue.
    [Range(typeof(TimeSpan), "00:00:01", "10675199.02:48:05.4775807")] // > 0
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
}
