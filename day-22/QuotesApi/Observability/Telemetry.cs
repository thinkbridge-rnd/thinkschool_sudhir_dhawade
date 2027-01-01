using System.Diagnostics;

namespace QuotesApi.Observability;

// AddSource in Program.cs must use ServiceName, or StartActivity returns null and custom
// spans are silently lost.
public static class Telemetry
{
    public const string ServiceName = "QuotesApi";

    public static readonly ActivitySource Source = new(ServiceName);

    // Tests use these constants too, so the names can't drift.
    public const string RotateRefreshTokenSpan = "rotate-refresh-token";
    public const string UserIdTag              = "user.id";
    public const string RefreshOutcomeTag      = "refresh_token.outcome";

    public static class RefreshOutcome
    {
        public const string Rotated       = "rotated";
        public const string ReuseDetected = "reuse-detected";
        public const string Invalid       = "invalid";
    }
}
