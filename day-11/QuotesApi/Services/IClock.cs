namespace QuotesApi.Services;

// "What time is it now?" behind an interface.
//
// Problem: code that calls DateTimeOffset.UtcNow directly is hard to test. To check that a
// token expires after 7 days you would have to wait 7 days.
// Solution: code asks IClock instead. The app uses SystemClock (the real time); tests
// register a fake clock and can jump forward in time.
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

// The real clock used by the running app.
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
