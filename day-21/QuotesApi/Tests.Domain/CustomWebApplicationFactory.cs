using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Tests.Domain;

// In-memory SQLite (unique name per factory), test secrets, and no Azure or OTLP calls.
public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"testdb_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = $"DataSource={_databaseName};Mode=Memory;Cache=Shared";

        // An in-memory SQLite database dies with its last connection; this one keeps it alive.
        _keeper = new SqliteConnection(cs);
        _keeper.Open();

        // No OTLP collector in tests: skip the exporter (tracing itself stays on).
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Safety net against KeyVault__Uri / AzureMonitor__ConnectionString in the environment
        // (checked by AzureIsolationTests).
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

        // Only gets past the startup check; replaced with SQLite below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        builder.ConfigureServices(services =>
        {
            // EF Core 8+ also registers IDbContextOptionsConfiguration<T>. Remove both, or the
            // SQL Server delegate stays ("two providers registered").
            var toRemove = services
                .Where(d =>
                    d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                    (d.ServiceType.IsGenericType &&
                     d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>) &&
                     d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)))
                .ToList();

            foreach (var d in toRemove)
                services.Remove(d);

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(cs));
        });
    }

    // Shut down the app first; closing the keeper connection then deletes the database.
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
