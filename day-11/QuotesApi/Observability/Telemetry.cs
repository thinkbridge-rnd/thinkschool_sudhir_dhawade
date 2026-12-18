using System.Diagnostics;

namespace QuotesApi.Observability;

// Names used for custom tracing, kept in one place.
//
// An ActivitySource is what you use to create your own spans (steps inside a trace),
// e.g. Telemetry.Source.StartActivity("rotate-refresh-token").
// Program.cs listens to it with AddSource(Telemetry.ServiceName). If the two names ever
// differ, nobody listens, StartActivity returns null, and every custom span is silently lost.
public static class Telemetry
{
    public const string ServiceName = "QuotesApi";

    public static readonly ActivitySource Source = new(ServiceName);

    // Span and tag names. Tests use these same constants, so they can't get out of sync.
    public const string RotateRefreshTokenSpan = "rotate-refresh-token";
    public const string UserIdTag              = "user.id";
    public const string RefreshOutcomeTag      = "refresh_token.outcome";

    // Possible values of the refresh_token.outcome tag.
    public static class RefreshOutcome
    {
        public const string Rotated       = "rotated";
        public const string ReuseDetected = "reuse-detected";
        public const string Invalid       = "invalid";
    }
}
