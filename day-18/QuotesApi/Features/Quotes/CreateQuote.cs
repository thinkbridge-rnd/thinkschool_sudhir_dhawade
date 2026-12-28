using MediatR;
using QuotesApi.BackgroundJobs;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Features.Quotes;

// Command: asks for a change. OwnerId comes from the token's "sub" claim (set by the
// endpoint), never from the request body.
public record CreateQuoteCommand(string Author, string Text, string OwnerId)
    : IRequest<Result<Quote>>;

// Write path: goes through the domain rules in Quote.Create, saves, then queues the email.
public class CreateQuoteHandler(
    IQuoteRepository repo,
    IClock clock,
    EmailQueue emailQueue,
    ILogger<CreateQuoteHandler> logger)
    : IRequestHandler<CreateQuoteCommand, Result<Quote>>
{
    public async Task<Result<Quote>> Handle(CreateQuoteCommand command, CancellationToken ct)
    {
        var result = Quote.Create(command.Author, command.Text, clock.UtcNow, command.OwnerId);

        // A rule was broken (empty text, too long, ...): return the error, save nothing.
        if (!result.IsSuccess)
            return result;

        var created = await repo.AddAsync(result.Value!, ct);

        // The quote is already saved, so a full queue only costs the email, not the request.
        if (!emailQueue.TryAdd(new EmailJob(created.Id, created.Author, created.Text)))
            logger.LogWarning("Email queue is full. No email for quote {QuoteId}", created.Id);

        return new Result<Quote>(created, null);
    }
}