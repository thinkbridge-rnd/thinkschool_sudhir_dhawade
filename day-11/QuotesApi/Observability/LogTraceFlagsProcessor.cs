using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace QuotesApi.Observability;

// Workaround for a bug: log lines written during a request never showed up in App Insights
// (the "traces" table), while logs written outside requests did.
//
// Why: every trace carries "flags". On .NET 10 a request's flags are
// Recorded | RandomTraceId (RandomTraceId is a newer W3C flag that only says the id was
// generated randomly). Log records copy those flags. The Azure Monitor exporter
// (Azure.Monitor.OpenTelemetry.Exporter 1.8.3, still in 1.10.0) only exports a log when its
// flags are EXACTLY "Recorded", so it dropped every log that had the extra bit.
//
// Fix: remove the RandomTraceId bit from each log record before it is exported. The
// Recorded bit (the real "keep this" decision) is untouched, so sampling still works.
// It must be added to the log pipeline BEFORE UseAzureMonitor() so it runs first
// (see Program.cs).
// Remove this class once the exporter checks only the Recorded bit.
public sealed class LogTraceFlagsProcessor : BaseProcessor<LogRecord>
{
    // OnEnd runs for each log record. "&= ~X" switches bit X off and keeps the others.
    public override void OnEnd(LogRecord data) =>
        data.TraceFlags &= ~ActivityTraceFlags.RandomTraceId;
}
