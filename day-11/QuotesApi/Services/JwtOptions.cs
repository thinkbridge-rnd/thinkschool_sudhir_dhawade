using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Services;

// Settings for our own JWT access tokens, bound from the "Jwt" configuration section.
// The attributes below ([Required], [MinLength], [Range]) are checked when the app starts
// (ValidateOnStart in ServiceExtensions). A missing or too-short key stops the app at boot,
// instead of making every login fail later.
//
// SigningKey is a secret and is never written in a committed appsettings file:
//   - Local development: dotnet user-secrets (key "Jwt:SigningKey")
//   - Production:        Key Vault secret "Jwt--SigningKey", which Azure Container Apps
//                        passes to the app as the environment variable Jwt__SigningKey
//   - Tests:             each test factory sets it with builder.UseSetting
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    // HMAC-SHA256 needs a key of at least 256 bits = 32 bytes. A shorter key would be easier
    // to brute-force.
    [Required, MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    // Written into every token, and checked again when a token comes back.
    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    // How long an access token is valid (appsettings.json: 00:15:00).
    // The Range only says "must be greater than zero"; the upper bound is TimeSpan.MaxValue.
    [Range(typeof(TimeSpan), "00:00:01", "10675199.02:48:05.4775807")] // > 0
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
}
