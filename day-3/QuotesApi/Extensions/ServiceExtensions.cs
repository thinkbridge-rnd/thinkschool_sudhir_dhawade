using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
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

        services.AddAuthorization();

        return services;
    }

    public static async Task ApplyDatabaseMigrationsAsync(
        this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync();

        // Seed a development user if none exist.
        if (!db.Users.Any())
        {
            db.Users.Add(new QuotesApi.Models.User
            {
                Email = "test@quotes.dev",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Passw0rd!")
            });
            await db.SaveChangesAsync();
        }
    }
}