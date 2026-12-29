using System.Net;
using System.Net.Mail;

namespace QuotesApi.BackgroundJobs;

// Email:From, Email:To and Email:Password come from user-secrets and are never logged.
public sealed class EmailSender(IConfiguration configuration)
{
    // No CancellationToken on purpose: a shutdown must not cut off an email being sent.
    public async Task SendAsync(QuoteCreatedEvent quoteCreated)
    {
        var emailFrom = configuration["Email:From"]
            ?? throw new InvalidOperationException("Email:From is not configured.");
        var emailTo = configuration["Email:To"]
            ?? throw new InvalidOperationException("Email:To is not configured.");
        var password = configuration["Email:Password"]
            ?? throw new InvalidOperationException("Email:Password is not configured.");
        var host = configuration["Email:Host"]
            ?? throw new InvalidOperationException("Email:Host is not configured.");

        using var client = new SmtpClient(host, configuration.GetValue<int>("Email:Port"))
        {
            EnableSsl = true, // STARTTLS: the connection is encrypted before the login
            Credentials = new NetworkCredential(emailFrom, password)
        };

        using var message = new MailMessage(emailFrom, emailTo)
        {
            Subject = "Quote created",
            Body = $"Quote {quoteCreated.QuoteId} was created.\n\n\"{quoteCreated.Text}\"\n- {quoteCreated.Author}"
        };

        await client.SendMailAsync(message);
    }
}
