using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using QuotesApi.Authorization;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class ServiceExtensions
{
    private const string SelfIssuedScheme = AuthSchemeSelector.SelfIssued;
    private const string EntraScheme = AuthSchemeSelector.Entra;
    private const string MultiScheme = "MultiScheme";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ConnectionStrings:DefaultConnection is a secret: user-secrets locally, Key Vault
        // secret "ConnectionStrings--DefaultConnection" in production. Fail fast if missing.
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Set it with " +
                "'dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<conn>\"' locally, " +
                "or Key Vault secret 'ConnectionStrings--DefaultConnection' in production.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, o => o.EnableRetryOnFailure()));

        services.AddSingleton<IClock, SystemClock>();

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<RefreshTokenService>();

        // Jwt:SigningKey is a secret. Locally it comes from user-secrets; in production
        // from Key Vault secret "Jwt--SigningKey" (AddAzureKeyVault in Program.cs maps
        // "--" to ":"). ValidateOnStart: a missing/short key fails at boot, not at login.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection(RefreshTokenOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<JwtFactory>();
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, SelfIssuedJwtBearerSetup>();

        var tenantId  = configuration["Entra:TenantId"]!;
        var entraAud  = configuration["Entra:Audience"]!;

        // MultiScheme reads the raw 'iss' claim without validating the token,
        // then forwards to SelfIssued or Entra based on who minted it.
        services.AddAuthentication(MultiScheme)
            .AddPolicyScheme(MultiScheme, MultiScheme, o =>
            {
                o.ForwardDefaultSelector = ctx =>
                    AuthSchemeSelector.Select(
                        ctx.Request.Headers[HeaderNames.Authorization].FirstOrDefault());
            })
            // Configured by SelfIssuedJwtBearerSetup from JwtOptions (registered above).
            .AddJwtBearer(SelfIssuedScheme)
            .AddJwtBearer(EntraScheme, o =>
            {
                o.MapInboundClaims = false;
                // Authority makes the middleware download Entra's OIDC discovery
                // document once and cache the public signing keys automatically.
                o.Authority = $"https://login.microsoftonline.com/{tenantId}/v2.0";
                o.Audience  = entraAud;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer   = $"https://login.microsoftonline.com/{tenantId}/v2.0",
                    ValidAudience = entraAud,
                    ClockSkew     = TimeSpan.Zero
                };
            });

        // Entra metadata/JWKS downloads go through the resilient named client
        // (timeout + retry + circuit breaker). Only the Entra scheme: the self-issued
        // scheme validates with a local symmetric key and makes no HTTP calls.
        services.AddEntraMetadataHttpClient();
        services.AddOptions<JwtBearerOptions>(EntraScheme)
            .Configure<IHttpClientFactory>((o, f) =>
                o.Backchannel = f.CreateClient(ResilienceExtensions.EntraMetadataClient));

        // Policy 1 — claim-based: token must carry scope = quotes.write
        // Policy 2 — custom requirement: user can only delete their own quote
        services.AddAuthorization(options =>
        {
            options.AddPolicy("can-edit-quotes",
                p => p.RequireClaim("scope", "quotes.write"));

            options.AddPolicy("can-delete-own-quote",
                p => p.AddRequirements(new OwnQuoteRequirement()));
        });

        // OwnQuoteHandler is scoped because it depends on IQuoteRepository (scoped).
        services.AddScoped<IAuthorizationHandler, OwnQuoteHandler>();

        return services;
    }

    public static async Task ApplyDatabaseMigrationsAsync(
        this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        if (config.GetValue<bool>("Database:SkipMigrations"))
            return;

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Test factories swap in in-memory SQLite, but the migrations are SQL Server-specific,
        // so SQLite builds the schema straight from the model instead.
        if (db.Database.IsSqlite())
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.MigrateAsync();

        // Seed two development users for testing ownership policies.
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