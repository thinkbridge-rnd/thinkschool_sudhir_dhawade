using BenchmarkDotNet.Attributes;
using Microsoft.EntityFrameworkCore;

[MemoryDiagnoser] // Enables memory usage diagnostics for the benchmarks
public class TrackingBenchmarks
{
    [Benchmark(Baseline = true)] // This benchmark will be used as the baseline for comparison
    public async Task<int> WithTracking()
    {
        using var db = new AppDbContext();
        var list = await db.Quotes.ToListAsync();
        return list.Count;
    }

    [Benchmark] // This benchmark will measure the performance without tracking
    public async Task<int> WithoutTracking()
    {
        using var db = new AppDbContext();
        var list = await db.Quotes.AsNoTracking().ToListAsync();
        return list.Count;
    }
}