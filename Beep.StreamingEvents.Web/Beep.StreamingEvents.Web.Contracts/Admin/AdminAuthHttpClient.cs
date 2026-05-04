using System.Net.Http.Json;
using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Contracts.Admin;

/// <summary>Typed HTTP client for admin auth (login, refresh, logout).</summary>
public sealed class AdminAuthHttpClient
{
    private readonly HttpClient _http;
    public AdminAuthHttpClient(HttpClient http) => _http = http;

    /// <summary>
    /// Returns the access token on success, or null on failure.
    /// The refresh token is automatically stored as an HttpOnly cookie by the API.
    /// </summary>
    public async Task<string?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        try
        {
            var resp = await _http.PostAsJsonAsync(
                "/api/admin/auth/login",
                new AdminLoginRequest(email, password),
                ct);

            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            var body = await resp.Content.ReadFromJsonAsync<AdminLoginResponse>(ct);
            return body?.AccessToken;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Rotates the refresh cookie and returns the new access token.
    /// Returns null when the refresh token is invalid/expired.
    /// </summary>
    public async Task<string?> RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var resp = await _http.PostAsync("/api/admin/auth/refresh", null, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            var body = await resp.Content.ReadFromJsonAsync<AdminLoginResponse>(ct);
            return body?.AccessToken;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            await _http.PostAsync("/api/admin/auth/logout", null, ct);
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
        }
    }
}
