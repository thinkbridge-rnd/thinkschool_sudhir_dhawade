using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public record LoginRequest(string Email, string Password);

public record TokenResponse(
    string AccessToken,
    int ExpiresIn);

public static class AuthEndpointExtensions
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        // POST /api/auth/login
        // Takes email + password, returns a signed JWT access token.
        // BCrypt.Verify does a constant-time comparison — safe against timing attacks.
        group.MapPost("/login", async (
            LoginRequest? request,
            AppDbContext db,
            JwtFactory jwt,
            CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Email)
                                || string.IsNullOrWhiteSpace(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["credentials"] = ["Email and password are required."]
                });

            var user = await db.Users
                .SingleOrDefaultAsync(u => u.Email == request.Email, ct);

            // Return 401 for both "user not found" and "wrong password".
            // Never reveal which one — that leaks valid email addresses.
            if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                return Results.Unauthorized();

            return Results.Ok(new TokenResponse(
                jwt.Create(user.Id),
                jwt.ExpiresInSeconds));
        });

        return app;
    }
}
