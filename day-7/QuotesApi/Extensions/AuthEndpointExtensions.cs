using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);

public record TokenResponse(
    string AccessToken,
    int ExpiresIn,
    string RefreshToken,
    int RefreshExpiresInDays);

public static class AuthEndpointExtensions
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        // POST /api/auth/login
        // Returns access token (short-lived) + refresh token (RefreshToken:Lifetime, single-use).
        group.MapPost("/login", async (
            LoginRequest? request,
            AppDbContext db,
            RefreshTokenService tokenSvc,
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

            var family = Guid.NewGuid();
            var (accessToken, rawRefresh) =
                await tokenSvc.IssueAsync(user.Id, family, ct);

            return Results.Ok(new TokenResponse(
                accessToken,
                ExpiresIn: jwt.ExpiresInSeconds,
                RefreshToken: rawRefresh,
                RefreshExpiresInDays: (int)tokenSvc.Lifetime.TotalDays));
        });

        // POST /api/auth/refresh
        // Rotate: validates + revokes old token, issues new pair.
        // If a revoked token is replayed, entire family is revoked (reuse detection).
        group.MapPost("/refresh", async (
            RefreshRequest? request,
            RefreshTokenService tokenSvc,
            JwtFactory jwt,
            CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["Refresh token is required."]
                });

            var result = await tokenSvc.RotateAsync(request.RefreshToken, ct);

            if (result is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Invalid refresh token",
                    detail: "Token is expired, revoked, or reuse was detected.");

            var (accessToken, rawRefresh) = result.Value;
            return Results.Ok(new TokenResponse(
                accessToken,
                ExpiresIn: jwt.ExpiresInSeconds,
                RefreshToken: rawRefresh,
                RefreshExpiresInDays: (int)tokenSvc.Lifetime.TotalDays));
        });

        // POST /api/auth/logout
        // Revokes the refresh token so it can never be used again.
        group.MapPost("/logout", async (
            LogoutRequest? request,
            RefreshTokenService tokenSvc,
            CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["Refresh token is required."]
                });

            await tokenSvc.RevokeAsync(request.RefreshToken, ct);
            return Results.NoContent();
        });

        return app;
    }
}
