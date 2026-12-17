using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;


var mode = args.Length > 0 ? args[0] : "demo"; // Determines the mode of operation: "demo", "edit", or "benchmark"

if (mode == "demo")
{
    using var db = new AppDbContext();
    var a = await db.Quotes.FirstAsync(q => q.Id == 1);
    var b = await db.Quotes.FirstAsync(q => q.Id == 1);
     // Checks if the same object is returned and how many entities are being tracked
    Console.WriteLine($"TRACKING   = same object? {ReferenceEquals(a, b)} | tracked: {db.ChangeTracker.Entries().Count()}");

    using var db2 = new AppDbContext();
    var c = await db2.Quotes.AsNoTracking().FirstAsync(q => q.Id == 1);
    var d = await db2.Quotes.AsNoTracking().FirstAsync(q => q.Id == 1);
    // Checks if the same object is returned and how many entities are being tracked without tracking
    Console.WriteLine($"NO TRACKING = same object? {ReferenceEquals(c, d)} | tracked: {db2.ChangeTracker.Entries().Count()}");
}


if (mode == "edit")
{
    using var db = new AppDbContext();
    var q1 = await db.Quotes.FirstAsync(q => q.Id == 1);
    q1.SoftDelete();
    db.ChangeTracker.DetectChanges();

    Console.WriteLine($"TRACKING = state: {db.Entry(q1).State} | rows saved: {await db.SaveChangesAsync()}");

    using var db2 = new AppDbContext();
    var q2 = await db2.Quotes.AsNoTracking().FirstAsync(q => q.Id == 2);
    q2.SoftDelete();
    Console.WriteLine($"NO TRACKING = state: {db2.Entry(q2).State} | rows saved: {await db2.SaveChangesAsync()}");
}


//command to run benchmarks: dotnet run -c Release -- benchmark
if (mode == "benchmark")
{
    BenchmarkDotNet.Running.BenchmarkRunner.Run<TrackingBenchmarks>();
}