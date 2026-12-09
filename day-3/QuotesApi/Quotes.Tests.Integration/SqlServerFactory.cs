using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration;

// Boots the real app against a real SQL Server 2022 container.
// IAsyncLifetime spins the container up before any test, tears it down after.
public sealed class SqlServerFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _db = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(1433))
        .Build();

    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        // Apply EF migrations so the schema is ready before any test runs.
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await _db.StopAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor is not null)
                services.Remove(descriptor);

            // Connection string is only available after InitializeAsync starts the container,
            // but ConfigureWebHost is called lazily on first CreateClient(), so it's ready.
            services.AddDbContext<AppDbContext>(o =>
                o.UseSqlServer(_db.GetConnectionString()));
        });
    }
}
