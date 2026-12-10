using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// Boots the real app in-memory with:
// - a unique named SQLite database per factory instance (keeper connection keeps it alive)
// - real IClock so JWT tokens are valid relative to actual time
public sealed class IntegrationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"inttest_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = $"DataSource={_dbName};Mode=Memory;Cache=Shared";

        // Keeper connection: keeps the in-memory database alive between EF operations.
        _keeper = new SqliteConnection(cs);
        _keeper.Open();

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

        builder.ConfigureServices(services =>
        {
            // Replace real SQLite with the unique in-memory database.
            var dbDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (dbDescriptor is not null)
                services.Remove(dbDescriptor);

            services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
