using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace QuotesApi.Observability;

// Workaround for logs missing from App Insights (traces table) while requests arrive.
//
// On .NET 10 a request Activity carries ActivityTraceFlags.Recorded | RandomTraceId (the
// W3C trace-context level 2 "random" bit), and log records copy those flags. The Azure
// Monitor exporter's trace-based log sampler (Azure.Monitor.OpenTelemetry.Exporter 1.8.3,
// still in 1.10.0) only exports a trace-correlated log when TraceFlags is exactly
// Recorded, so every log written during a request was dropped.
//
// RandomTraceId only says how the trace id was generated; clearing it keeps the sampling
// decision (the Recorded bit) intact, so logs still follow their request's sampling.
// Must be added to the log pipeline BEFORE UseAzureMonitor() so it runs first.
// Remove once the exporter tests the Recorded bit instead of comparing for equality.
public sealed class LogTraceFlagsProcessor : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord data) =>
        data.TraceFlags &= ~ActivityTraceFlags.RandomTraceId;
}
