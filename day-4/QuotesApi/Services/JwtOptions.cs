using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Services;

// Bound from the "Jwt" section and validated at startup (ValidateOnStart), so a missing
// or short key stops the app from booting instead of failing on the first login.
// SigningKey is a secret: never in a committed appsettings file.
//   - Local dev:  dotnet user-secrets (Jwt:SigningKey)
//   - Production: Key Vault secret "Jwt--SigningKey" via AddAzureKeyVault in Program.cs
//   - Tests/CI:   each WebApplicationFactory sets it with builder.UseSetting
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    // HMAC-SHA256 needs at least 256 bits of key material.
    [Required, MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    [Range(typeof(TimeSpan), "00:00:01", "10675199.02:48:05.4775807")] // > 0
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
}
