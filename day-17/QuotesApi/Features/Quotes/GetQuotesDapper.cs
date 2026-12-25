using Dapper;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;

namespace QuotesApi.Features.Quotes;

// Same result as GetQuotesHandler, but with hand-written SQL through Dapper.
public class GetQuotesDapper(AppDbContext db)
{
    public async Task<QuotesPage> HandleAsync(int page, int size, CancellationToken ct)
    {
        // Reuses EF's connection string and connection. Dapper opens it if it is closed.
        var connection = db.Database.GetDbConnection();

        // Dapper skips EF's query filter, so the soft-delete rule is written by hand here.
        const string sql = """
            SELECT COUNT(*) FROM Quotes WHERE IsDeleted = 0;

            SELECT Id, Text, Author, CreatedAt
            FROM Quotes
            WHERE IsDeleted = 0
            ORDER BY Id
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """;

        using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
            sql,
            new { Skip = (page - 1) * size, Take = size },
            cancellationToken: ct));

        var total = await multi.ReadSingleAsync<int>();
        var items = (await multi.ReadAsync<QuoteListItem>()).AsList();

        return new QuotesPage(page, size, total, items);
    }
}