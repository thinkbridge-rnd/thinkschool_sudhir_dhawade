using System.Net;
using System.Net.Mail;

namespace QuotesApi.BackgroundJobs;

// Email:UserName and Email:Password come from user-secrets and are never logged.
public sealed class EmailSender(IConfiguration configuration)
{
    // No CancellationToken on purpose: a shutdown must not cut off an email being sent.
    public async Task SendAsync(EmailJob job)
    {
        var userName = configuration["Email:UserName"]
            ?? throw new InvalidOperationException("Email:UserName is not configured.");
        var password = configuration["Email:Password"]
            ?? throw new InvalidOperationException("Email:Password is not configured.");
        var host = configuration["Email:Host"]
            ?? throw new InvalidOperationException("Email:Host is not configured.");

        using var client = new SmtpClient(host, configuration.GetValue<int>("Email:Port"))
        {
            EnableSsl = true, // STARTTLS: the connection is encrypted before the login
            Credentials = new NetworkCredential(userName, password)
        };

        using var message = new MailMessage(userName, "sudhirdhawade05@gmail.com")
        {
            Subject = "Quote created",
            Body = $"Quote {job.QuoteId} was created.\n\n\"{job.Text}\"\n- {job.Author}"
        };

        await client.SendMailAsync(message);
    }
}
