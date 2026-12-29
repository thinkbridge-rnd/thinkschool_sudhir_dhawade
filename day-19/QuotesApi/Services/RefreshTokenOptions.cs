using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Services;

public sealed record RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    // The Range only means "> 0"; the upper bound is TimeSpan.MaxValue.
    [Range(typeof(TimeSpan), "00:00:01", "10675199.02:48:05.4775807")] // > 0
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromDays(7);
}
