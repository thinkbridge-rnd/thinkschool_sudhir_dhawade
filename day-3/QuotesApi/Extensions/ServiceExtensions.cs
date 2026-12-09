using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using QuotesApi.Authorization;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class ServiceExtensions
{
    private const string SelfIssuedScheme = "SelfIssued";
    private const string EntraScheme = "Entra";
    private const string MultiScheme = "MultiScheme";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(
                configuration.GetConnectionString("DefaultConnection")));

        services.AddSingleton<IClock, SystemClock>();

        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<RefreshTokenService>();

        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));
        services.AddSingleton<JwtFactory>();

        var jwtKey    = configuration["Jwt:Key"]!;
        var tenantId  = configuration["Entra:TenantId"]!;
        var entraAud  = configuration["Entra:Audience"]!;

        // MultiScheme reads the raw 'iss' claim without validating the token,
        // then forwards to SelfIssued or Entra based on who minted it.
        services.AddAuthentication(MultiScheme)
            .AddPolicyScheme(MultiScheme, MultiScheme, o =>
            {
                o.ForwardDefaultSelector = ctx =>
                {
                    var header = ctx.Request.Headers[HeaderNames.Authorization]
                                            .FirstOrDefault();
                    if (header?.StartsWith("Bearer ") == true)
                    {
                        var raw = header["Bearer ".Length..].Trim();
                        var handler = new JsonWebTokenHandler();
                        if (handler.CanReadToken(raw) &&
                            handler.ReadJsonWebToken(raw).Issuer
                                   .Contains("microsoftonline.com",
                                             StringComparison.OrdinalIgnoreCase))
                            return EntraScheme;
                    }
                    return SelfIssuedScheme;
                };
            })
            .AddJwtBearer(SelfIssuedScheme, o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer      = "quotes-api",
                    ValidAudience    = "quotes-client",
                    IssuerSigningKey = new SymmetricSecurityKey(
                                           Encoding.UTF8.GetBytes(jwtKey)),
                    ValidAlgorithms  = [SecurityAlgorithms.HmacSha256],
                    ClockSkew        = TimeSpan.Zero
                };
            })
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