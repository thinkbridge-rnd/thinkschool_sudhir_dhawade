namespace QuotesApi.Services;

// Lets tests control "now" (e.g. token expiry) with a fake clock.
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
