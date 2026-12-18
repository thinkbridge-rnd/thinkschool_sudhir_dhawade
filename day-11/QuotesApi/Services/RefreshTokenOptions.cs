using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Services;

// Settings for refresh tokens, bound from the "RefreshToken" configuration section and
// checked when the app starts.
public sealed record RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    // How long a refresh token stays valid (appsettings.json: 7.00:00:00 = 7 days).
    // The Range only says "must be greater than zero"; the upper bound is TimeSpan.MaxValue.
    [Range(typeof(TimeSpan), "00:00:01", "10675199.02:48:05.4775807")] // > 0
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromDays(7);
}
