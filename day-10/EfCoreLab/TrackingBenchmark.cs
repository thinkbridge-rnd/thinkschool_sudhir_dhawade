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
// | Method          | Mean     | Ratio | Allocated | Alloc Ratio |
// |---------------- |---------:|------:|----------:|------------:|
// | WithTracking    | 36.03 ms |  1.00 |  12.23 MB |        1.00 |
// | WithoutTracking | 24.15 ms |  0.67 |    6.7 MB |        0.55 |