using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration;

// Test host that runs the real app against a REAL SQL Server, not SQLite.
//
// Why: production uses SQL Server. SQLite behaves differently in some places (SQL dialect,
// types, case sensitivity, transactions), so a bug can pass on SQLite and still fail in
// production. These tests close that gap.
//
// How: Testcontainers starts a throwaway SQL Server 2022 Docker container for the tests
// and deletes it afterwards. Docker must be running on the machine.
//
// IAsyncLifetime is an xUnit hook: InitializeAsync runs once before the tests that use
// this fixture, DisposeAsync once after them. Starting a container takes seconds, so it is
// shared by all SQL Server test classes (see SqlServerCollection.cs).
public sealed class SqlServerFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // The container definition. It does not start until StartAsync is called.
    // The wait strategy makes StartAsync wait until SQL Server's port 1433 accepts connections.
    private readonly MsSqlContainer _db = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(1433))
        .Build();

    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        // Touching Services boots the app host (ConfigureWebHost below runs now, after the
        // container is up, so its connection string is known). Then create the schema.
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    // Stops (and removes) the container, then shuts down the app host.
    public new async Task DisposeAsync()
    {
        await _db.StopAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // builder.UseSetting(key, value) overrides a configuration value for this test host
        // only, with higher priority than appsettings.json, user-secrets and env vars.

        // No OTLP collector runs in tests, so turn the OTLP exporter off.
        // Tracing itself stays on.
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Tests and CI must never call Azure. The app loads Key Vault only when KeyVault:Uri
        // is set. appsettings files no longer set it, but a developer or CI machine could set
        // it with a KeyVault__Uri environment variable, so blank it here as a safety net.
        // Blank the Azure Monitor connection string for the same reason, so no telemetry
        // exporter tries to send data to Application Insights.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        // Jwt:SigningKey is a secret and is never committed (user-secrets locally; in
        // production Azure Container Apps injects it from Key Vault as an environment
        // variable). Set a test-only key so tests/CI never depend on either.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // The app throws at startup if ConnectionStrings:DefaultConnection is missing.
        // This dummy value only gets past that check; the database registration is
        // replaced in ConfigureServices below with one that points at the container.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        builder.ConfigureServices(services =>
        {
            // Remove the app's own SQL Server registration (which uses the dummy connection
            // string) so it can be re-registered with the container's connection string.
            // EF Core 8+ registers both DbContextOptions<T> and IDbContextOptionsConfiguration<T>.
            // Removing only the options object leaves the app's config delegate behind, so EF
            // would still apply the old setup. Remove both.
            var toRemove = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>) &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)))
                .ToList();

            foreach (var d in toRemove)
                services.Remove(d);

            // GetConnectionString() returns the address, port and password of the running container.
            services.AddDbContext<AppDbContext>(o =>
                o.UseSqlServer(_db.GetConnectionString()));
        });

        // Skip the app's startup migration step. The schema is created by EnsureCreatedAsync
        // in InitializeAsync instead. Note: this also skips the app's user seeding, so the
        // test users (test@quotes.dev) do not exist in this database.
        builder.UseSetting("Database:SkipMigrations", "true");
    }
}
