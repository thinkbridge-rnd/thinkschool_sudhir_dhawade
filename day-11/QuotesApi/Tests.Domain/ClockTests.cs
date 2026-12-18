using QuotesApi.Models;

namespace Tests.Domain;

// Checks that Quote.Create takes "now" as a parameter instead of reading the system clock.
// Code that reads DateTime.Now internally can't be tested reliably, because the time
// changes on every run.
public class ClockTests
{
    // Problem it prevents: if Quote.Create ignored the time we pass in and used the real
    // clock, CreatedAt could not be tested and could not be controlled (e.g. by IClock).
    // We pass a frozen time and check that exactly that value is stored.
    [Fact]
    public void Quote_Create_uses_provided_time_not_system_time()
    {
        var frozen = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

        var result = Quote.Create("Marcus Aurelius", "You have power over your mind.", frozen, ownerId: "1");

        Assert.True(result.IsSuccess);
        Assert.Equal(frozen, result.Value!.CreatedAt);
    }
}
