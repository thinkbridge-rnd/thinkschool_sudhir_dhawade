using QuotesApi.Services;

namespace Tests.Domain;

// NOTE: unused. Tests pass a DateTimeOffset directly or use an NSubstitute IClock instead.
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = start;
}
