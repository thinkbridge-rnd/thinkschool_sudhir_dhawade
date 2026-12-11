using Microsoft.AspNetCore.Diagnostics;
using QuotesApi.Models;

namespace QuotesApi.Extensions;

public class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context,
        Exception exception,
        CancellationToken cancellationToken)
    {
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

        return true;
    }
}