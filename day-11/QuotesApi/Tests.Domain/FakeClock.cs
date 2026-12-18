using QuotesApi.Services;

namespace Tests.Domain;

// A hand-made IClock for tests: it returns whatever time you give it, and you can
// change it later by setting UtcNow. With a fake clock, time-based code (expiry,
// CreatedAt) gives the same result on every run, unlike the real clock.
// NOTE: nothing uses this class at the moment. The tests that need a fixed time
// either pass a DateTimeOffset directly or use an NSubstitute mock of IClock.
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = start;
}
