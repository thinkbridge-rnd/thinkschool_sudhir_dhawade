using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration;

// Runs the app against a real SQL Server 2022 container (Testcontainers; Docker must be running),
// because SQLite differs from production in dialect, types and case sensitivity.
// One container is shared by all SqlServer test classes (see SqlServerCollection.cs).
public sealed class SqlServerFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // The wait strategy makes StartAsync wait until port 1433 accepts connections.
    private readonly MsSqlContainer _db = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(1433))
        .Build();

    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        // Touching Services boots the host now, after the container is up.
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
        // No OTLP collector in tests; tracing itself stays on.
        builder.UseSetting("OpenTelemetry:OtlpExporter:Enabled", "false");

        // Safety net: a machine may have KeyVault__Uri or AzureMonitor__ConnectionString set.
        builder.UseSetting("KeyVault:Uri", "");
        builder.UseSetting("AzureMonitor:ConnectionString", "");

        // Turns the Service Bus publisher and worker off.
        builder.UseSetting("ServiceBus:Namespace", "");

        // Tests run as Development, which points at the real local Redis. Empty = memory only.
        builder.UseSetting("ConnectionStrings:Redis", "");

        // User-secrets hold real Gmail credentials; localhost means no test sends a real email.
        builder.UseSetting("Email:Host", "localhost");

        // Test-only key.
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-at-least-32-characters!!");

        // Only gets past the startup check; replaced with the container's connection below.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=dummy;Database=dummy");

        builder.ConfigureServices(services =>
        {
            // Remove both EF Core registrations (see IntegrationFactory), then point at the container.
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

        // The schema comes from EnsureCreatedAsync in InitializeAsync. This also skips the user
        // seeding, so test@quotes.dev does not exist in this database.
        builder.UseSetting("Database:SkipMigrations", "true");
    }
}
