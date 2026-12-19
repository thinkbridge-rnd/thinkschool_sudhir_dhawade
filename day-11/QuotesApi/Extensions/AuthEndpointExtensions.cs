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

            // Same 401 for unknown email and wrong password, so accounts can't be enumerated.
            if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                return Results.Unauthorized();

            // A new family per login, so a reused (stolen) token ends only this session.
            var family = Guid.NewGuid();
            var (accessToken, rawRefresh) =
                await tokenSvc.IssueAsync(user.Id, family, ct);

            return Results.Ok(new TokenResponse(
                accessToken,
                ExpiresIn: jwt.ExpiresInSeconds,
                RefreshToken: rawRefresh,
                RefreshExpiresInDays: (int)tokenSvc.Lifetime.TotalDays));
        });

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

            // One generic 401 for every failure reason, so an attacker learns nothing.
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

        // Always 204, even for an unknown token, so it reveals nothing. Access tokens already
        // issued stay valid until they expire (they are checked without a database lookup).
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
