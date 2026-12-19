using QuotesApi.Models;

namespace Tests.Domain;

public class ClockTests
{
    // If Create used the real clock, CreatedAt could not be tested or controlled (IClock).
    [Fact]
    public void Quote_Create_uses_provided_time_not_system_time()
    {
        var frozen = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

        var result = Quote.Create("Marcus Aurelius", "You have power over your mind.", frozen, ownerId: "1");

        Assert.True(result.IsSuccess);
        Assert.Equal(frozen, result.Value!.CreatedAt);
    }
}
