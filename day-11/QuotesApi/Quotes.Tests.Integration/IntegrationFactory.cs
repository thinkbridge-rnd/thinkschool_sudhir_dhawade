using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// The test host used by almost every integration test in this project.
//
// WebApplicationFactory<Program> starts the REAL app (the same Program.cs, middleware,
// auth, endpoints) inside the test process. No port is opened: CreateClient() returns an
// HttpClient that talks to the app in memory. So a test sends a real HTTP request and
// checks the real HTTP response, but it runs fast and needs no web server.
//
// This factory changes only what a test machine cannot or should not use:
// - the database: the app's SQL Server is swapped for an in-memory SQLite database.
//   Each factory instance gets its own uniquely named database, so test classes never
//   see each other's data.
// - secrets and Azure: test values replace the real secrets, and anything that would call
//   Azure is switched off.
// The clock is NOT replaced: the app's real IClock is used, so tokens minted by tests
// are valid relative to the actual current time.
public sealed class IntegrationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"inttest_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Mode=Memory;Cache=Shared" = an in-memory SQLite database that several
        // connections can share by name.
        var cs = $"DataSource={_dbName};Mode=Memory;Cache=Shared";

        // An in-memory SQLite database is deleted as soon as its last connection closes.
        // EF Core opens and closes connections all the time, so this "keeper" connection
        // stays open for the factory's whole life to keep the data alive between requests.
        _keeper = new SqliteConnection(cs);
        _keeper.Open();

        // builder.UseSetting(key, value) overrides a configuration value for this test host
        // only, with higher priority than appsettings.json, user-secrets and env vars.

        // No OTLP collector runs in tests, so turn the OTLP exporter off.
        // Tracing itself stays on, so tracing tests can still capture spans.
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
        // The app requires at least 32 characters.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // The app throws at startup if ConnectionStrings:DefaultConnection is missing.
        // This dummy value only gets past that check; it is never used, because the
        // SQL Server registration is replaced with SQLite in ConfigureServices below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        // ConfigureServices lets the test change the app's dependency injection setup.
        builder.ConfigureServices(services =>
        {
            // Swap the app's SQL Server database for the unique in-memory SQLite database.
            // EF Core 8+ registers both DbContextOptions<T> and IDbContextOptionsConfiguration<T>.
            // Removing only the options object leaves the app's SQL Server config delegate behind,
            // which causes "two providers registered" at runtime. Remove both.
            var toRemove = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>) &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)))
                .ToList();

            foreach (var d in toRemove)
                services.Remove(d);

            // On startup the app sees SQLite, builds the schema with EnsureCreated (the
            // migrations are SQL Server-only) and seeds the test users (test@quotes.dev).
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs));
        });
    }

    // Close the keeper connection after the app shuts down; this deletes the database.
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
