using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Middleware;

// Problem: many requests run at the same time, so their log lines are mixed together.
// When something fails, how do you find all the lines of THAT one request?
//
// Solution: give every log line a TraceId property, the same for all lines of one request.
// This middleware runs first for each request and puts the id into Serilog's LogContext;
// every log line written while the request is being handled picks it up automatically.
//
// The id is the W3C trace id of the current OpenTelemetry Activity, so it is the SAME id you
// see in the tracing tool (Jaeger / App Insights). That lets you jump from a log line to its
// trace. If there is no Activity, ASP.NET Core's own request id is used instead.
public sealed class TraceIdLoggingMiddleware(RequestDelegate next)
{
    public const string PropertyName = "TraceId";

    public async Task InvokeAsync(HttpContext ctx)
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier;

        // The property is attached only inside this "using" block, i.e. for the rest of this
        // request, and removed afterwards.
        using (LogContext.PushProperty(PropertyName, traceId))
        {
            await next(ctx);
        }
    }
}
