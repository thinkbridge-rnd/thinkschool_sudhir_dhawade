using QuotesApi.Models;

namespace QuotesApi.Repositories;

// Everything the app can do with quotes in the database.
// Endpoints depend on this interface, not on EF Core directly. That keeps database code in
// one place, and tests can replace it with a fake implementation.
public interface IQuoteRepository
{
    // One page of quotes, ordered by Id, plus the total number of quotes.
    Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(
        int page,
        int size,
        CancellationToken cancellationToken);

    // The quote with this id, or null if there is none.
    Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    // Inserts a new quote and returns it with its database-generated Id filled in.
    Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken);

    // Saves changes to an existing quote (used for soft delete).
    Task UpdateAsync(
        Quote quote,
        CancellationToken cancellationToken);

    // Permanently removes the row. Returns false if it didn't exist.
    // Currently not used by any endpoint (DELETE does a soft delete instead).
    Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken);
}
