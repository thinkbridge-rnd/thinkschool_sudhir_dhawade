using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

// Puts the OpenTelemetry trace id on every log line of the request, so logs link to traces.
// Falls back to TraceIdentifier when there is no Activity.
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
