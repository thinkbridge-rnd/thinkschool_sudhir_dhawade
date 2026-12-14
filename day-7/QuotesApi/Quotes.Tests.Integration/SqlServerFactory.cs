using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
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

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    public new async Task DisposeAsync()
    {
        await _db.StopAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // No OTLP collector in tests: skip the exporter (tracing itself stays on).
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Never reach Azure from tests/CI. appsettings.Development.json sets KeyVault:Uri
        // and WebApplicationFactory runs as Development, so blank it explicitly. Blank the
        // connection string too, so no Azure Monitor exporter starts even if an env var sets it.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        // Jwt:SigningKey is a secret (user-secrets locally, Key Vault in prod). Set a
        // test-only key here so tests/CI never depend on either.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // The app fails fast without a connection string. This dummy only gets past that
        // check; the real database provider is replaced in ConfigureServices below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        builder.ConfigureServices(services =>
        {
            // EF Core 8+ registers both DbContextOptions<T> and IDbContextOptionsConfiguration<T>.
            // Removing only the options object leaves the SQLite config delegate behind, which
            // causes "two providers registered" at runtime. Remove both.
            var toRemove = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>) &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)))
                .ToList();

            foreach (var d in toRemove)
                services.Remove(d);

            services.AddDbContext<AppDbContext>(o =>
                o.UseSqlServer(_db.GetConnectionString()));
        });

        // Skip Program.cs MigrateAsync — schema is created by EnsureCreatedAsync in InitializeAsync.
        builder.UseSetting("Database:SkipMigrations", "true");
    }
}
