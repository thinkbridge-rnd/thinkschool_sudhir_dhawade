using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Features.Quotes;

BenchmarkRunner.Run<ListBenchmark>();

// Compares the two list implementations directly: no HTTP, no MediatR dispatch.
[MemoryDiagnoser]
public class ListBenchmark
{
    private DbContextOptions<AppDbContext> _options = null!;

    [GlobalSetup]
    public void Setup()
    {
        // The connection string comes from an environment variable, so no password is in code.
        var conn = Environment.GetEnvironmentVariable("LAB_CONN")
            ?? throw new InvalidOperationException("Set LAB_CONN first.");
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(conn).Options;
    }

    [Benchmark(Baseline = true)]
    public async Task<QuotesPage> Ef()
    {
        // A new context per call, like one per HTTP request.
        await using var db = new AppDbContext(_options);
        return await new GetQuotesHandler(db)
            .Handle(new GetQuotesQuery(1, 20), CancellationToken.None);
    }

    [Benchmark]
    public async Task<QuotesPage> Dapper()
    {
        await using var db = new AppDbContext(_options);
        return await new GetQuotesDapper(db).HandleAsync(1, 20, CancellationToken.None);
    }
}