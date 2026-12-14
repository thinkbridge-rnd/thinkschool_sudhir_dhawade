using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

// Pushes a TraceId onto Serilog's LogContext so every log line written while
// this request is in flight carries the same id. Uses the W3C trace id from
// Activity.Current so it matches OpenTelemetry traces; falls back to
// HttpContext.TraceIdentifier when no Activity exists.
public sealed class TraceIdLoggingMiddleware(RequestDelegate next)
{
    public const string PropertyName = "TraceId";

    public async Task InvokeAsync(HttpContext ctx)
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier;

        using (LogContext.PushProperty(PropertyName, traceId))
        {
            await next(ctx);
        }
    }
}
