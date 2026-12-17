using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;
using Microsoft.Extensions.Logging;

public class AppDbContext : DbContext
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public bool LogSql { get; set; }

    public AppDbContext(bool logSql = false)
    {
        LogSql = logSql;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var conn = Environment.GetEnvironmentVariable("LAB_CONN")
            ?? throw new InvalidOperationException("Set LAB_CONN first.");

        options.UseSqlServer(conn);

        if (LogSql)
        {
            options.LogTo(Console.WriteLine,
                        new[] { DbLoggerCategory.Database.Command.Name },
                        LogLevel.Information)
                .EnableSensitiveDataLogging();
        }
    }
}