using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class ServiceExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(
                configuration.GetConnectionString("DefaultConnection")));

        // Singleton: one instance for the app's lifetime.
        // Safe here because SystemClock has no mutable state.
        services.AddSingleton<IClock, SystemClock>();

        // Scoped: one instance per HTTP request.
        // Repositories share the same DbContext within a request.
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();

        // JwtFactory is singleton — it only reads config and IClock, both singletons.
        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));
        services.AddSingleton<JwtFactory>();
        services.AddScoped<TokenService>();

        // Wire JWT Bearer authentication.
        // The API validates incoming tokens against the same key used to mint them.
        var jwtKey = configuration["Jwt:Key"]!;
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = "quotes-api",
                    ValidAudience = "quotes-client",
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero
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