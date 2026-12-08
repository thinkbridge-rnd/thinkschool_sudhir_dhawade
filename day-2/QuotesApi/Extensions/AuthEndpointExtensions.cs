using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);

public static class AuthEndpointExtensions
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        // POST /api/auth/login
        // Verifies credentials, returns access + refresh token pair.
        group.MapPost("/login", async (
            LoginRequest? request,
            AppDbContext db,
            TokenService tokens,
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

            // Same 401 for wrong email and wrong password — never reveal which.
            if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                return Results.Unauthorized();

            // Each login starts a new family so reuse detection can revoke the whole session.
            var pair = await tokens.IssueAsync(user.Id, Guid.NewGuid(), ct);
            return Results.Ok(pair);
        });

        // POST /api/auth/refresh
        // Exchanges a valid refresh token for a new access + refresh pair.
        // The old refresh token is immediately revoked (single-use rotation).
        group.MapPost("/refresh", async (
            RefreshRequest? request,
            TokenService tokens,
            CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["Refresh token is required."]
                });

            var pair = await tokens.RefreshAsync(request.RefreshToken, ct);
            return pair is not null ? Results.Ok(pair) : Results.Unauthorized();
        });

        // POST /api/auth/logout
        // Revokes the refresh token so it can't be used again.
        group.MapPost("/logout", async (
            RefreshRequest? request,
            TokenService tokens,
            CancellationToken ct) =>
        {
            if (request is not null && !string.IsNullOrWhiteSpace(request.RefreshToken))
                await tokens.LogoutAsync(request.RefreshToken, ct);

            return Results.NoContent();
        });

        return app;
    }
}
