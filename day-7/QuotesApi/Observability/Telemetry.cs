using System.Diagnostics;

namespace QuotesApi.Observability;

// The app's single ActivitySource for custom spans.
// Program.cs registers it with AddSource(Telemetry.ServiceName): if the names ever
// differ, the SDK has no listener for this source and every custom span is silently
// dropped (StartActivity returns null).
public static class Telemetry
{
    public const string ServiceName = "QuotesApi";

    public static readonly ActivitySource Source = new(ServiceName);

    // Span + tag names, shared with tests so they can't drift.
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
