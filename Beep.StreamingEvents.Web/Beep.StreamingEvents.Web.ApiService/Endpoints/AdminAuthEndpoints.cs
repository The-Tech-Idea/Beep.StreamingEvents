using Beep.StreamingEvents.Web.ApiService.Administration.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

/// <summary>
/// Authentication endpoints for admin users (local-auth mode).
/// /api/admin/auth/login    — public: issues JWT + refresh cookie  
/// /api/admin/auth/refresh  — public: rotates tokens  
/// /api/admin/auth/logout   — requires valid JWT cookie
/// </summary>
public static class AdminAuthEndpoints
{
    private const string RefreshCookieName = "beep_admin_rt";
    private static readonly CookieOptions RefreshCookieOptions = new()
    {
        HttpOnly  = true,
        Secure    = true,
        SameSite  = SameSiteMode.Strict,
        Path      = "/api/admin/auth",
        MaxAge    = TimeSpan.FromDays(7),
    };

    public static IEndpointRouteBuilder MapAdminAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/auth")
            .WithTags("Admin Auth");

        // POST /api/admin/auth/login
        group.MapPost("/login", async (
            [FromBody] LoginRequest request,
            IAdminLoginService loginSvc,
            HttpContext http,
            CancellationToken ct) =>
        {
            var result = await loginSvc.LoginAsync(request, ct).ConfigureAwait(false);
            if (!result.Success)
                return Results.Unauthorized();

            http.Response.Cookies.Append(RefreshCookieName, result.RefreshToken!, RefreshCookieOptions);

            return Results.Ok(new
            {
                result.AccessToken,
                result.ExpiresInSeconds,
            });
        }).AllowAnonymous();

        // POST /api/admin/auth/refresh
        group.MapPost("/refresh", async (
            IAdminLoginService loginSvc,
            HttpContext http,
            CancellationToken ct) =>
        {
            var rawToken = http.Request.Cookies[RefreshCookieName];
            if (string.IsNullOrWhiteSpace(rawToken))
                return Results.Unauthorized();

            var result = await loginSvc.RefreshAsync(rawToken, ct).ConfigureAwait(false);
            if (!result.Success)
            {
                http.Response.Cookies.Delete(RefreshCookieName);
                return Results.Unauthorized();
            }

            http.Response.Cookies.Append(RefreshCookieName, result.RefreshToken!, RefreshCookieOptions);
            return Results.Ok(new
            {
                result.AccessToken,
                result.ExpiresInSeconds,
            });
        }).AllowAnonymous();

        // POST /api/admin/auth/logout
        group.MapPost("/logout", async (
            IAdminLoginService loginSvc,
            HttpContext http,
            CancellationToken ct) =>
        {
            var rawToken = http.Request.Cookies[RefreshCookieName];
            var userId   = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";
            await loginSvc.LogoutAsync(rawToken, userId, ct).ConfigureAwait(false);
            http.Response.Cookies.Delete(RefreshCookieName);
            return Results.NoContent();
        }).RequireAuthorization("AdminPolicy");

        return app;
    }
}
