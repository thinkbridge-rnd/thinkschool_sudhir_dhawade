using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// In-memory SQLite (unique name per factory), test secrets, and nothing that calls Azure.
// The clock is NOT replaced: tokens minted by tests are valid against the real time.
public sealed class IntegrationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"inttest_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = $"DataSource={_dbName};Mode=Memory;Cache=Shared";

        // An in-memory SQLite database dies with its last connection; this one keeps it alive.
        _keeper = new SqliteConnection(cs);
        _keeper.Open();

        // No OTLP collector in tests; tracing itself stays on, so tracing tests can capture spans.
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Safety net: a developer or CI machine may have KeyVault__Uri or
        // AzureMonitor__ConnectionString set as environment variables.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        // Turns the Service Bus publisher and worker off.
        builder.UseSetting("ServiceBus:Namespace", "");

        // Tests run as Development, which points at the real local Redis. Empty = memory only.
        builder.UseSetting("ConnectionStrings:Redis", "");

        // User-secrets hold real Gmail credentials; localhost means no test sends a real email.
        builder.UseSetting("Email:Host", "localhost");

        // Test-only key; the app requires at least 32 characters.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // Only gets past the startup check; the registration is replaced with SQLite below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        builder.ConfigureServices(services =>
        {
            // EF Core 8+ also registers IDbContextOptionsConfiguration<T>. Removing only the options
            // leaves the SQL Server delegate behind ("two providers registered"), so remove both.
            var toRemove = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>) &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)))
                .ToList();

            foreach (var d in toRemove)
                services.Remove(d);

            // Startup then runs EnsureCreated (the migrations are SQL Server-only) and seeds the users.
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs));
        });
    }

    // Closing the keeper connection after shutdown deletes the database.
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
