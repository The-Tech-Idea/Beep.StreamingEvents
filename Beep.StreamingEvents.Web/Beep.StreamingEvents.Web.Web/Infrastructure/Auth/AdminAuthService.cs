using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Beep.StreamingEvents.Web.Contracts.Admin;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Beep.StreamingEvents.Web.Web.Infrastructure.Auth;

/// <summary>
/// Manages admin authentication state in the Blazor Server UI.
/// Stores the JWT access-token in sessionStorage (client-side) via JS interop.
/// The HttpOnly refresh cookie is handled transparently by the browser.
/// </summary>
public sealed class AdminAuthService
{
    private const string StorageKey = "beep_admin_at";

    private readonly AdminAuthHttpClient _authClient;
    private readonly AdminSetupHttpClient _setupClient;
    private readonly NavigationManager _nav;
    private readonly IJSRuntime _js;

    private string? _accessToken;
    private ClaimsPrincipal _currentUser = new(new ClaimsIdentity());

    public event Action? AuthStateChanged;

    public AdminAuthService(
        AdminAuthHttpClient authClient,
        AdminSetupHttpClient setupClient,
        NavigationManager nav,
        IJSRuntime js)
    {
        _authClient  = authClient;
        _setupClient = setupClient;
        _nav         = nav;
        _js          = js;
    }

    public ClaimsPrincipal CurrentUser => _currentUser;
    public bool IsAuthenticated => _currentUser.Identity?.IsAuthenticated ?? false;
    public string? DisplayName => _currentUser.FindFirst(ClaimTypes.Name)?.Value;
    public string? Role        => _currentUser.FindFirst(ClaimTypes.Role)?.Value;

    /// <summary>Call once from App.razor OnInitializedAsync to hydrate from storage.</summary>
    public async Task InitAsync()
    {
        // Try session storage first
        var stored = await ReadStorageAsync();
        if (!string.IsNullOrWhiteSpace(stored) && !IsExpired(stored))
        {
            SetToken(stored);
            return;
        }

        // Attempt silent refresh via HttpOnly cookie
        var refreshed = await _authClient.RefreshAsync();
        if (!string.IsNullOrWhiteSpace(refreshed))
        {
            await WriteStorageAsync(refreshed);
            SetToken(refreshed);
        }
    }

    public async Task<bool> LoginAsync(string email, string password)
    {
        var token = await _authClient.LoginAsync(email, password);
        if (token is null) return false;

        await WriteStorageAsync(token);
        SetToken(token);
        AuthStateChanged?.Invoke();
        return true;
    }

    public async Task LogoutAsync()
    {
        await _authClient.LogoutAsync();
        await ClearStorageAsync();
        _accessToken = null;
        _currentUser = new(new ClaimsIdentity());
        AuthStateChanged?.Invoke();
        _nav.NavigateTo("/admin/login");
    }

    /// <summary>Returns a valid access token, silently refreshing via cookie if needed.</summary>
    public async Task<string?> GetAccessTokenAsync()
    {
        if (!string.IsNullOrWhiteSpace(_accessToken) && !IsExpired(_accessToken))
            return _accessToken;

        var refreshed = await _authClient.RefreshAsync();
        if (refreshed is null)
        {
            await LogoutAsync();
            return null;
        }

        await WriteStorageAsync(refreshed);
        SetToken(refreshed);
        return _accessToken;
    }

    // ── Setup guard ───────────────────────────────────────────────────────────

    /// <summary>
    /// Checks whether first-time setup is complete.
    /// Redirects to /admin/setup if not.
    /// </summary>
    public async Task EnsureSetupAsync()
    {
        var complete = await _setupClient.IsSetupCompleteAsync();
        if (!complete)
            _nav.NavigateTo("/admin/setup/step1", forceLoad: false);
    }

    /// <summary>
    /// Ensures the current user is authenticated.
    /// Redirects to /admin/login if not.
    /// </summary>
    public void EnsureAuthenticated()
    {
        if (!IsAuthenticated)
            _nav.NavigateTo("/admin/login");
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private void SetToken(string token)
    {
        _accessToken = token;
        _currentUser = ParseToken(token);
    }

    private static ClaimsPrincipal ParseToken(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var jwt     = handler.ReadJwtToken(token);
            var id      = new ClaimsIdentity(jwt.Claims, "AdminJwt");
            return new ClaimsPrincipal(id);
        }
        catch
        {
            return new ClaimsPrincipal(new ClaimsIdentity());
        }
    }

    private static bool IsExpired(string token)
    {
        try
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            return jwt.ValidTo < DateTime.UtcNow.AddMinutes(1);
        }
        catch { return true; }
    }

    private async Task<string?> ReadStorageAsync()
    {
        try { return await _js.InvokeAsync<string?>("sessionStorage.getItem", StorageKey); }
        catch { return null; }
    }

    private async Task WriteStorageAsync(string token)
    {
        try { await _js.InvokeVoidAsync("sessionStorage.setItem", StorageKey, token); }
        catch { /* During prerender JS is unavailable — ignore */ }
    }

    private async Task ClearStorageAsync()
    {
        try { await _js.InvokeVoidAsync("sessionStorage.removeItem", StorageKey); }
        catch { }
    }
}
