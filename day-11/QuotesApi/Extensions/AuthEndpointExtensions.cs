using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

// ---- Request / response shapes (JSON bodies) of the auth endpoints ----------------
public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);

// Returned by /login and /refresh.
//   AccessToken          - short-lived JWT (15 minutes). Send it on every API call as
//                          "Authorization: Bearer <token>".
//   ExpiresIn            - access token lifetime in seconds.
//   RefreshToken         - long-lived random string (7 days). Used ONLY with /refresh to get
//                          a new pair when the access token expires, so the user doesn't
//                          have to log in again. Each refresh token works exactly once.
//   RefreshExpiresInDays - refresh token lifetime in days.
public record TokenResponse(
    string AccessToken,
    int ExpiresIn,
    string RefreshToken,
    int RefreshExpiresInDays);

// Endpoints for logging in and managing a login session:
//   POST /api/auth/login   - email + password -> access token + refresh token
//   POST /api/auth/refresh - refresh token -> NEW access token + NEW refresh token
//   POST /api/auth/logout  - refresh token -> revoked (can't be used any more)
//
// Why two tokens? A short-lived access token limits the damage if it is stolen (it stops
// working within 15 minutes). The refresh token keeps the user logged in for days without
// asking for the password again. All refresh-token logic lives in RefreshTokenService.
public static class AuthEndpointExtensions
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        // All routes below start with /api/auth.
        var group = app.MapGroup("/api/auth");

        // POST /api/auth/login
        // Checks email + password and starts a new login session.
        group.MapPost("/login", async (
            LoginRequest? request,
            AppDbContext db,
            RefreshTokenService tokenSvc,
            JwtFactory jwt,
            CancellationToken ct) =>
        {
            // 400 if the body is missing or a field is empty.
            if (request is null || string.IsNullOrWhiteSpace(request.Email)
                                || string.IsNullOrWhiteSpace(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["credentials"] = ["Email and password are required."]
                });

            var user = await db.Users
                .SingleOrDefaultAsync(u => u.Email == request.Email, ct);

            // BCrypt.Verify hashes the typed password the same way and compares it with the
            // stored hash; the real password is never stored.
            // The same 401 is returned for "no such user" and "wrong password". Different
            // answers would let an attacker find out which email addresses have accounts.
            if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                return Results.Unauthorized();

            // Each login starts a new token "family". Every refresh token later created from
            // this login shares the family id, so if one of them is ever stolen and reused,
            // the whole family (this login session) can be shut down at once.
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
        // "Rotation": the client sends its refresh token; the server marks it as used and
        // returns a brand-new access token AND a brand-new refresh token.
        // If an already-used refresh token is sent again, someone may have stolen it, so the
        // whole family is revoked and the user must log in again ("reuse detection").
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

            // null means the token was unknown, expired, revoked, already used, or lost a race
            // with another request using the same token.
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

        // POST /api/auth/logout
        // Revokes the given refresh token so it can never be used again.
        // Always answers 204, even for an unknown token, so it reveals nothing.
        // Note: an access token already handed out stays valid until it expires (max 15 min),
        // because access tokens are checked without a database lookup.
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
