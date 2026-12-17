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

if (mode == "sql")
{
    using var db = new AppDbContext { LogSql = true };
    var original = await db.Quotes.Where(q => q.Id <= 5).ToListAsync();
    Console.WriteLine($"Loaded {original.Count} quotes");

    Console.WriteLine("---- PROJECTED ----");
    var projected = await db.Quotes
        .Where(q => q.Id <= 5)
        .Select(q => new QuoteDto(q.Id, q.Author))
        .ToListAsync();
    Console.WriteLine($"Loaded {projected.Count} dtos");
}

if (mode == "client")
{
    // Original query (BAD)
    using var db = new AppDbContext { LogSql = true };

    Console.WriteLine("---- BAD: filter runs in C# ----");
    var all = await db.Quotes.ToListAsync();
    Console.WriteLine($"DB returned {all.Count} rows");
    var bad = all.Where(q => q.Text.Length < 25)
                    .Take(5)
                    .ToList();
    Console.WriteLine($"Final result: {bad.Count} rows");

    //EF core sql - 
    // SELECT [q].[Id], [q].[Author], [q].[CreatedAt], [q].[IsDeleted], [q].[OwnerId], [q].[Text]
    // FROM [Quotes] AS [q]
    
    //DB returned 10000 rows
    //Final result: 5

    //----------------------------------------------------

    //Projected query (GOOD)
    using var db2 = new AppDbContext { LogSql = true };
    Console.WriteLine("---- GOOD: filter runs in SQL ----");
    var good = await db2.Quotes
        .Where(q => q.Text.Length < 25 )
        .Select(q => new QuoteDto(q.Id, q.Author))
        .Take(5)
        .ToListAsync();
    Console.WriteLine($"Final result: {good.Count}");

    // EF Core SQL - 

    // SELECT TOP(@p) [q].[Id], [q].[Author]
    // FROM [Quotes] AS [q]
    // WHERE CAST(LEN([q].[Text]) AS int) < 25

    //Final result: 5


    //------------------------------------------------------

    //Client evaluation caught and fixed

    // Caught: Because of calling ToListAsync() before Where(), all records are loaded into application memory before filtering.

    // Fixed: Call Where() before ToListAsync() so EF Core translates the condition into SQL.



    
    
}