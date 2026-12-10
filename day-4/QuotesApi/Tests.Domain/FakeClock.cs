using QuotesApi.Services;

namespace Tests.Domain;

public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = start;
}
