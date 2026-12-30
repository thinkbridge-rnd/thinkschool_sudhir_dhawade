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

// Write path: goes through the domain rules in Quote.Create, saves, then publishes the event.
public class CreateQuoteHandler(
    IQuoteRepository repo,
    IClock clock,
    QuoteEventPublisher publisher)
    : IRequestHandler<CreateQuoteCommand, Result<Quote>>
{
    public async Task<Result<Quote>> Handle(CreateQuoteCommand command, CancellationToken ct)
    {
        var result = Quote.Create(command.Author, command.Text, clock.UtcNow, command.OwnerId);

        // A rule was broken (empty text, too long, ...): return the error, save nothing.
        if (!result.IsSuccess)
            return result;

        var created = await repo.AddAsync(result.Value!, ct);

        // Logs its own errors and never throws, so a failed publish still returns 201.
        await publisher.PublishAsync(new QuoteCreatedEvent(created.Id, created.Author, created.Text));

        return new Result<Quote>(created, null);
    }
}