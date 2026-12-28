using System.Diagnostics;

namespace QuotesApi.BackgroundJobs;

// Sends queued emails one at a time.
public sealed class EmailBackgroundService(
    EmailQueue queue,
    EmailSender sender,
    ILogger<EmailBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Not ReadAllAsync: it keeps returning waiting jobs after the token is cancelled.
        while (!stoppingToken.IsCancellationRequested)
        {
            EmailJob job;
            try
            {
                job = await queue.ReadAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await SendAsync(job);
        }

        logger.LogInformation("Email service stopped. Jobs left: {JobsLeft}", queue.Count);
    }

    private async Task SendAsync(EmailJob job)
    {
        logger.LogInformation("Sending email for quote {QuoteId}", job.QuoteId);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            await sender.SendAsync(job);
            logger.LogInformation("Email for quote {QuoteId} sent in {ElapsedMs} ms",
                job.QuoteId, stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            // Catch everything: one failed email must not stop the service.
            logger.LogError(ex, "Email for quote {QuoteId} failed after {ElapsedMs} ms",
                job.QuoteId, stopwatch.ElapsedMilliseconds);
        }
    }
}
