using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Tests.Domain;

// Starts the real app (Program.cs) in memory so tests can send HTTP requests to it
// through factory.CreateClient(). No real web server or port is used.
// WebApplicationFactory<Program> does the hosting. This subclass changes the parts that
// must differ in tests:
//   - the database is an in-memory SQLite database instead of SQL Server,
//   - secrets get safe test values, so tests don't need user-secrets or Key Vault,
//   - nothing in Azure (Key Vault, Azure Monitor) or an OTLP collector is ever contacted.
// Each factory instance gets its own named in-memory SQLite database, so test classes
// don't see each other's data.
public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"testdb_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    // Runs before the app starts. Settings added with builder.UseSetting take priority
    // over appsettings.json, user-secrets and environment variables.
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Mode=Memory" keeps the database in RAM. "Cache=Shared" lets all connections
        // with the same name see the same database.
        var cs = $"DataSource={_databaseName};Mode=Memory;Cache=Shared";

        // An in-memory SQLite database is deleted when its last connection closes.
        // EF opens and closes a connection for almost every operation (including the
        // EnsureCreated call at startup), so we hold one connection open for the
        // factory's whole lifetime.
        _keeper = new SqliteConnection(cs);
        _keeper.Open();

        // No OTLP collector in tests: skip the exporter (tracing itself stays on).
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Never reach Azure from tests/CI. No appsettings file sets KeyVault:Uri any more,
        // but someone may have KeyVault__Uri (or AzureMonitor__ConnectionString) in their
        // environment. Blanking both here is a safety net: Program.cs then skips Key Vault
        // and no Azure Monitor exporter starts. AzureIsolationTests checks this.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        // Jwt:SigningKey is a secret (user-secrets locally; in production Azure Container
        // Apps injects it as an environment variable from Key Vault). Use a test-only key
        // here so tests/CI depend on neither. It must be at least 32 characters, because
        // the app validates the length at startup.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // The app throws at startup without a connection string. This dummy only gets past
        // that check; ConfigureServices below swaps SQL Server for SQLite, so it is never used.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        // Changes the app's service registrations after Program.cs has added them.
        builder.ConfigureServices(services =>
        {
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

            // Register AppDbContext again, pointing at the in-memory SQLite database.
            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(cs));
        });
    }

    // Shut down the app first, then close the keeper connection. Closing it deletes the
    // in-memory database.
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
