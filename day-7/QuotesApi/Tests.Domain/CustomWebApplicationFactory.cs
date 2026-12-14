using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;

namespace Tests.Domain;

// Each factory instance gets its own named in-memory SQLite database.
// A keeper connection is held open so the database survives between EF operations.
public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"testdb_{Guid.NewGuid():N}";
    private SqliteConnection? _keeper;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = $"DataSource={_databaseName};Mode=Memory;Cache=Shared";

        // Keep at least one open connection so the in-memory database is not dropped
        // between EF operations (migrations open+close a connection per statement).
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

        // The app fails fast without a connection string. This dummy only gets past that
        // check; the real database provider is replaced in ConfigureServices below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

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

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(cs));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keeper?.Dispose();
    }
}
