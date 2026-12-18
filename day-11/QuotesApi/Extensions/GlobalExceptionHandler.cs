using Microsoft.AspNetCore.Diagnostics;
using QuotesApi.Models;

namespace QuotesApi.Extensions;

// Last line of defence for errors. Any exception that an endpoint doesn't catch ends up
// here (registered in Program.cs with AddExceptionHandler + UseExceptionHandler).
//
// Without it the client would get an empty 500 or, worse, a stack trace that reveals
// internal details. With it the client always gets a clean JSON "Problem Details"
// response, and the full error is written to the logs for developers.
public class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // Case 1: a business rule of a Collection was broken (e.g. a 51st item, a duplicate
        // quote, a name that is too short). That is the CLIENT's mistake, so answer
        // 400 Bad Request with the rule's message, and log only a warning.
        if (exception is CollectionRuleViolationException ruleViolation)
        {
            logger.LogWarning(
                "Collection rule violated on {Path}: {Reason}",
                context.Request.Path,
                ruleViolation.Message);

            context.Response.StatusCode = StatusCodes.Status400BadRequest;

            await Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid collection operation",
                detail: ruleViolation.Message
            ).ExecuteAsync(context);

            return true;
        }

        // Case 2: anything else is a bug or an outage on OUR side. Log it as an error with
        // the full exception, but send the client only a generic message.
        logger.LogError(
            exception,
            "Unhandled exception on {Path}",
            context.Request.Path);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;

        await Results.Problem(
            statusCode: 500,
            title: "Internal Server Error",
            detail: "Something went wrong. Please try again."
        ).ExecuteAsync(context);

        // true = "handled, stop looking for another handler".
        return true;
    }
}
