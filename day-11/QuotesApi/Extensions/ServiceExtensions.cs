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

// Registers everything the app needs (dependency injection) in one place, so Program.cs
// stays short. Also contains the startup step that prepares the database.
public static class ServiceExtensions
{
    // Names of the authentication "schemes" (= ways to validate a token).
    // The app accepts tokens from two different issuers:
    //   SelfIssued - tokens this API creates itself at POST /api/auth/login.
    //   Entra      - tokens issued by Microsoft Entra ID (Azure AD) for company users.
    // MultiScheme is a small router that looks at each token and picks one of the two.
    private const string SelfIssuedScheme = AuthSchemeSelector.SelfIssued;
    private const string EntraScheme = AuthSchemeSelector.Entra;
    private const string MultiScheme = "MultiScheme";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ---- Database -------------------------------------------------------------
        // The connection string is a secret, so it is never in appsettings.json.
        // Locally it comes from user-secrets (e.g. the Docker SQL Server on localhost,1433);
        // in production Container Apps injects it from Key Vault as an environment variable.
        // If it is missing we stop right here with a clear message, instead of failing
        // later with a confusing error on the first database call.
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Set it with " +
                "'dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<conn>\"' locally, " +
                "or Key Vault secret 'ConnectionStrings--DefaultConnection' in production.");

        // EF Core with SQL Server. EnableRetryOnFailure automatically retries a query when
        // SQL Server reports a short-lived (transient) error, e.g. a dropped connection or
        // Azure SQL briefly moving the database. Without it such blips would become 500s.
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, o => o.EnableRetryOnFailure()));

        // ---- Application services -------------------------------------------------
        // Lifetimes: Singleton = one instance for the whole app; Scoped = one instance per
        // HTTP request. Anything that uses AppDbContext (which is scoped) must be scoped too.
        //
        // IClock instead of DateTimeOffset.UtcNow directly: tests can swap in a fake clock
        // and control "now" (e.g. to test token expiry without waiting).
        services.AddSingleton<IClock, SystemClock>();

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<RefreshTokenService>();

        // ---- JWT settings ---------------------------------------------------------
        // Binds the "Jwt" section of configuration to JwtOptions and checks the rules on
        // that class ([Required], [MinLength(32)], ...).
        // ValidateOnStart: the check runs when the app starts. A missing or too-short
        // signing key stops the app at boot, rather than every login failing at runtime.
        // Jwt:SigningKey is a secret: user-secrets locally, Key Vault in production.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection(RefreshTokenOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        // JwtFactory creates (signs) our own access tokens.
        services.AddSingleton<JwtFactory>();
        // SelfIssuedJwtBearerSetup tells the "SelfIssued" scheme how to validate those same
        // tokens, using the same JwtOptions, so signing and validation always agree.
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, SelfIssuedJwtBearerSetup>();

        // Entra (Azure AD) settings from appsettings.json: which tenant (organisation) we
        // trust and which audience (our app's registration id) tokens must be issued for.
        var tenantId  = configuration["Entra:TenantId"]!;
        var entraAud  = configuration["Entra:Audience"]!;

        // ---- Authentication -------------------------------------------------------
        // MultiScheme is the default scheme. For every request it only peeks at the token's
        // issuer ('iss' claim) WITHOUT trusting it, and forwards the request to the matching
        // real scheme (SelfIssued or Entra), which then does the full validation.
        // See Authorization/AuthSchemeSelector.cs.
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
                // Keep claim names exactly as they are in the token ("sub", "scope")
                // instead of renaming them to long Microsoft claim-type URLs.
                o.MapInboundClaims = false;
                // Authority: the middleware downloads Entra's public "discovery document"
                // from this address once, learns the public keys Entra signs tokens with,
                // and caches them. That is how it can check an Entra token's signature.
                o.Authority = $"https://login.microsoftonline.com/{tenantId}/v2.0";
                o.Audience  = entraAud;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    // Only accept tokens from OUR tenant, issued for OUR app.
                    ValidIssuer   = $"https://login.microsoftonline.com/{tenantId}/v2.0",
                    ValidAudience = entraAud,
                    // No grace period: a token is rejected the moment it expires
                    // (the default would allow 5 extra minutes).
                    ClockSkew     = TimeSpan.Zero
                };
            });

        // Downloading Entra's keys is our only outgoing HTTP call. If Entra is slow or down,
        // login checks must not hang. So the download goes through an HttpClient with a
        // timeout, retries and a circuit breaker (see ResilienceExtensions.cs).
        // Only the Entra scheme needs this: SelfIssued tokens are checked with a local key
        // and make no network calls.
        services.AddEntraMetadataHttpClient();
        services.AddOptions<JwtBearerOptions>(EntraScheme)
            .Configure<IHttpClientFactory>((o, f) =>
                o.Backchannel = f.CreateClient(ResilienceExtensions.EntraMetadataClient));

        // ---- Authorization policies -----------------------------------------------
        // Endpoints refer to these names in .RequireAuthorization("...").
        //   "can-edit-quotes"      - the caller must be logged in AND have the permission
        //                            "quotes.write". Our login tokens carry it in a "scope"
        //                            claim (see JwtFactory); Entra tokens carry it in an "scp"
        //                            claim, often next to others ("quotes.read quotes.write").
        //                            ScopeClaims.HasScope understands both.
        //                            No token -> 401; token without the permission -> 403.
        //   "can-delete-own-quote" - custom rule: you may only delete a quote you created.
        //                            Checked by OwnQuoteHandler.
        services.AddAuthorization(options =>
        {
            options.AddPolicy("can-edit-quotes",
                p => p.RequireAuthenticatedUser()
                      .RequireAssertion(ctx => ScopeClaims.HasScope(ctx.User, "quotes.write")));

            options.AddPolicy("can-delete-own-quote",
                p => p.AddRequirements(new OwnQuoteRequirement()));
        });

        // OwnQuoteHandler needs IQuoteRepository to look up the quote's owner. The repository
        // is scoped (one per request), so the handler must be scoped as well.
        services.AddScoped<IAuthorizationHandler, OwnQuoteHandler>();

        return services;
    }

    // Runs once at startup (called from Program.cs) before the app accepts requests:
    // makes sure the database schema is up to date and that the test users exist.
    public static async Task ApplyDatabaseMigrationsAsync(
        this IServiceProvider services)
    {
        // AppDbContext is a scoped service and there is no HTTP request at startup,
        // so we create a temporary scope to get one.
        await using var scope = services.CreateAsyncScope();

        // Some tests set Database:SkipMigrations=true because they prepare the database
        // themselves.
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        if (config.GetValue<bool>("Database:SkipMigrations"))
            return;

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Real database (SQL Server): apply any migrations (files in Migrations/) that
        // haven't run yet, so the tables match the code.
        // Tests use an in-memory SQLite database instead. The migration files contain
        // SQL Server-specific SQL that SQLite can't run, so for SQLite we create the
        // tables directly from the model with EnsureCreated.
        if (db.Database.IsSqlite())
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.MigrateAsync();

        // Seed two users so login and the "delete only your own quote" rule can be tried
        // out by hand. Both use the password "Passw0rd!". Passwords are never stored as
        // plain text: BCrypt stores a slow, salted hash.
        // Note: this runs in EVERY environment, production included.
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