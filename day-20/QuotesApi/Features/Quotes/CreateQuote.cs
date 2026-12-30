using MediatR;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Features.Quotes;

// Command: asks for a change. OwnerId comes from the token's "sub" claim (set by the
// endpoint), never from the request body.
public record CreateQuoteCommand(string Author, string Text, string OwnerId)
    : IRequest<Result<Quote>>;

// Write path: goes through the domain rules in Quote.Create, then saves the quote.
// The repository also saves an outbox row; OutboxRelay publishes the event from it.
public class CreateQuoteHandler(
    IQuoteRepository repo,
    IClock clock)
    : IRequestHandler<CreateQuoteCommand, Result<Quote>>
{
    public async Task<Result<Quote>> Handle(CreateQuoteCommand command, CancellationToken ct)
    {
        var result = Quote.Create(command.Author, command.Text, clock.UtcNow, command.OwnerId);

        // A rule was broken (empty text, too long, ...): return the error, save nothing.
        if (!result.IsSuccess)
            return result;

        var created = await repo.AddAsync(result.Value!, ct);

        return new Result<Quote>(created, null);
    }
}