using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

public class AppDbContext : DbContext
{
    public DbSet<Quote> Quotes => Set<Quote>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var conn = Environment.GetEnvironmentVariable("LAB_CONN")
            ?? throw new InvalidOperationException("Set LAB_CONN first.");
            
        options.UseSqlServer(conn);
    }
}