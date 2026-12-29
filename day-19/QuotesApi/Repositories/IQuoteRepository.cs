using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<(List<Quote> Items, int TotalCount)> GetPagedAsync(
        int page,
        int size,
        CancellationToken cancellationToken);

    Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken);

    Task UpdateAsync(
        Quote quote,
        CancellationToken cancellationToken);

    // Hard delete; not used by any endpoint (DELETE does a soft delete).
    Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken);
}
