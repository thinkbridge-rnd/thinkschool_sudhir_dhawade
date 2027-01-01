using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using BCrypt.Net;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using QuotesApi.Authorization;
using QuotesApi.BackgroundJobs;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class ServiceExtensions
{
    // MultiScheme routes each request to SelfIssued or Entra based on the token's issuer.
    private const string SelfIssuedScheme = AuthSchemeSelector.SelfIssued;
    private const string EntraScheme = AuthSchemeSelector.Entra;
    private const string MultiScheme = "MultiScheme";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Fail fast at startup instead of on the first database call.
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Set it with " +
                "'dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<conn>\"' locally, " +
                "or Key Vault secret 'ConnectionStrings--DefaultConnection' in production.");

        // Retries transient SQL errors (dropped connection, Azure SQL failover) instead of 500s.
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, o => o.EnableRetryOnFailure()));

        // IClock so tests can control "now".
        services.AddSingleton<IClock, SystemClock>();

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<RefreshTokenService>();

        // Two cache layers: this process's memory (30 s), then Redis (1 min).
        services.AddHybridCache(options =>
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                LocalCacheExpiration = TimeSpan.FromSeconds(30),
                Expiration = TimeSpan.FromMinutes(1)
            });

        // HybridCache uses Redis when it is registered. Without it, only memory is used.
        var redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(o => o.Configuration = redisConnection);

            // Move the Redis cache to a key and put ResilientRedisCache (Polly) in its place, so
            // HybridCache gets the protected one.
            var redis = services.Last(d => d.ServiceType == typeof(IDistributedCache));
            services.Remove(redis);
            services.Add(new ServiceDescriptor(
                typeof(IDistributedCache), ResilientRedisCache.InnerCacheKey,
                redis.ImplementationType!, redis.Lifetime));
            services.AddSingleton<IDistributedCache, ResilientRedisCache>();
        }

        // "Quote created" events: the request saves an outbox row, the relay publishes it to
        // Service Bus, the worker handles it. An empty namespace turns relay and worker off.
        services.AddSingleton<EmailSender>();
        var serviceBusNamespace = configuration["ServiceBus:Namespace"];
        if (!string.IsNullOrWhiteSpace(serviceBusNamespace))
        {
            services.AddSingleton(_ =>
                new ServiceBusClient(serviceBusNamespace, new DefaultAzureCredential()));
            services.AddSingleton<QuoteEventPublisher>();
            services.AddHostedService<OutboxRelay>();
            services.AddHostedService<QuoteEventsWorker>();
        }

        // ValidateOnStart: a missing or too-short signing key stops the app at boot.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection(RefreshTokenOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<JwtFactory>();
        // Validates with the same JwtOptions that JwtFactory signs with, so the two can't drift.
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, SelfIssuedJwtBearerSetup>();

        var tenantId  = configuration["Entra:TenantId"]!;
        var entraAud  = configuration["Entra:Audience"]!;

        // MultiScheme only peeks at the untrusted 'iss' claim to pick a scheme; that scheme then
        // does the full validation. See AuthSchemeSelector.
        services.AddAuthentication(MultiScheme)
            .AddPolicyScheme(MultiScheme, MultiScheme, o =>
            {
                o.ForwardDefaultSelector = ctx =>
                    AuthSchemeSelector.Select(
                        ctx.Request.Headers[HeaderNames.Authorization].FirstOrDefault());
            })
            // Settings come from SelfIssuedJwtBearerSetup (registered above).
            .AddJwtBearer(SelfIssuedScheme)
            .AddJwtBearer(EntraScheme, o =>
            {
                // Keep "sub"/"scope" as-is instead of Microsoft claim-type URLs.
                o.MapInboundClaims = false;
                o.Authority = $"https://login.microsoftonline.com/{tenantId}/v2.0";
                o.Audience  = entraAud;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer   = $"https://login.microsoftonline.com/{tenantId}/v2.0",
                    ValidAudience = entraAud,
                    // No 5-minute grace period after expiry.
                    ClockSkew     = TimeSpan.Zero
                };
            });

        // Downloading Entra's signing keys is the only outgoing HTTP call. Timeout, retry and
        // circuit breaker keep token checks from hanging when Entra is slow or down.
        services.AddEntraMetadataHttpClient();
        services.AddOptions<JwtBearerOptions>(EntraScheme)
            .Configure<IHttpClientFactory>((o, f) =>
                o.Backchannel = f.CreateClient(ResilienceExtensions.EntraMetadataClient));

        // Our tokens carry the permission in "scope", Entra tokens in "scp"; ScopeClaims handles both.
        // Reads need the app role "Quotes.Read", which only the proxy's managed identity has.
        // Missing setting = enforced. Only appsettings.Development.json turns it off.
        var requireReadRole = configuration.GetValue("Auth:RequireReadRole", true);

        services.AddAuthorization(options =>
        {
            options.AddPolicy("can-read-quotes", p =>
            {
                if (requireReadRole)
                    p.RequireAuthenticatedUser().RequireClaim("roles", "Quotes.Read");
                else
                    p.RequireAssertion(_ => true);
            });

            options.AddPolicy("can-edit-quotes",
                p => p.RequireAuthenticatedUser()
                      .RequireAssertion(ctx => ScopeClaims.HasScope(ctx.User, "quotes.write")));

            options.AddPolicy("can-delete-own-quote",
                p => p.AddRequirements(new OwnQuoteRequirement()));
        });

        // Scoped because it uses the scoped IQuoteRepository.
        services.AddScoped<IAuthorizationHandler, OwnQuoteHandler>();

        return services;
    }

    public static async Task ApplyDatabaseMigrationsAsync(
        this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        // Set by test factories that create the schema themselves.
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        if (config.GetValue<bool>("Database:SkipMigrations"))
            return;

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // SQLite (tests): the migrations contain SQL Server-only SQL, so build tables from the model.
        if (db.Database.IsSqlite())
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.MigrateAsync();

        // Note: runs in EVERY environment, production included (known test password).
        if (!db.Users.Any())
        {
            db.Users.AddRange(
                new QuotesApi.Models.User
                {
                    Email = "test@quotes.dev",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Passw0rd!")
                },
                new QuotesApi.Models.User
                {
                    Email = "other@quotes.dev",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Passw0rd!")
                });

            await db.SaveChangesAsync();
        }
    }
}