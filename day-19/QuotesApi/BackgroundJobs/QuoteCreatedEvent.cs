namespace QuotesApi.BackgroundJobs;

// The JSON body of a message on the quote-events topic.
public sealed record QuoteCreatedEvent(int QuoteId, string Author, string Text);
