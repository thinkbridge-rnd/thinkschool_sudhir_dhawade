using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace QuotesApi.Observability;

// Workaround: the Azure Monitor exporter (1.8.3) exports a log only when its trace flags are
// exactly Recorded, but .NET 10 also sets RandomTraceId, so logs written during a request were
// dropped. Clearing that bit keeps Recorded (sampling) intact. Must run before UseAzureMonitor().
// Remove once the exporter checks only the Recorded bit.
public sealed class LogTraceFlagsProcessor : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord data) =>
        data.TraceFlags &= ~ActivityTraceFlags.RandomTraceId;
}
