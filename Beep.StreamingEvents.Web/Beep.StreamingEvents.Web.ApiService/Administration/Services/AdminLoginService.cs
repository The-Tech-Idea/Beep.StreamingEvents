using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Beep.StreamingEvents.Web.ApiService.Administration.Stores;
using Microsoft.IdentityModel.Tokens;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Services;

// ── DTOs ─────────────────────────────────────────────────────────────────────

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResult(
    bool    Success,
    string? AccessToken,
    string? RefreshToken,
    int     ExpiresInSeconds,
    string? Error);

public sealed record RefreshResult(
    bool    Success,
    string? AccessToken,
    string? RefreshToken,
    int     ExpiresInSeconds,
    string? Error);

// ── Interface ─────────────────────────────────────────────────────────────────

public interface IAdminLoginService
{
    Task<LoginResult>   LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<RefreshResult> RefreshAsync(string refreshToken, CancellationToken ct = default);
    Task               LogoutAsync(string? refreshToken, string userId, CancellationToken ct = default);
}

// ── Implementation ────────────────────────────────────────────────────────────

public sealed class AdminLoginService : IAdminLoginService
{
    // Lockout settings
    private const int  MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Token settings
    private const int AccessTokenMinutes  = 60;
    private const int RefreshTokenDays    = 7;

    private readonly IAdminDbContext    _db;
    private readonly IAdminSetupStore   _setup;
    private readonly AdminPasswordHasher _hasher;
    private readonly IConfiguration     _config;
    private readonly ILogger<AdminLoginService> _log;

    public AdminLoginService(
        IAdminDbContext db,
        IAdminSetupStore setup,
        AdminPasswordHasher hasher,
        IConfiguration config,
        ILogger<AdminLoginService> log)
    {
        _db     = db;
        _setup  = setup;
        _hasher = hasher;
        _config = config;
        _log    = log;
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return Fail("Email and password are required.");

        var user = await _db.GetUserByEmailAsync(request.Email.Trim(), ct).ConfigureAwait(false);
        if (user is null)
        {
            // Constant-time delay to prevent user enumeration
            await Task.Delay(Random.Shared.Next(50, 120), ct).ConfigureAwait(false);
            return Fail("Invalid credentials.");
        }

        // Lockout check
        if (user.LockedUntil.HasValue && user.LockedUntil > DateTime.UtcNow)
            return Fail($"Account locked. Try again after {user.LockedUntil:T} UTC.");

        if (!user.IsActive)
            return Fail("Account is disabled.");

        // Password verification
        if (!_hasher.Verify(user, user.PasswordHash, request.Password))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockedUntil = DateTime.UtcNow.Add(LockoutDuration);
                _log.LogWarning("Admin account locked: {Email}", user.Email);
            }
            await _db.UpsertUserAsync(user, ct).ConfigureAwait(false);
            return Fail("Invalid credentials.");
        }

        // Success — reset counters
        user.FailedLoginAttempts = 0;
        user.LockedUntil        = null;
        user.LastLoginAt        = DateTime.UtcNow;
        await _db.UpsertUserAsync(user, ct).ConfigureAwait(false);

        var (access, refreshRaw, refreshHash) = await IssueTokensAsync(user, ct).ConfigureAwait(false);
        _log.LogInformation("Admin login: {Email}", user.Email);
        return new LoginResult(true, access, refreshRaw, AccessTokenMinutes * 60, null);
    }

    public async Task<RefreshResult> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return new RefreshResult(false, null, null, 0, "Token required.");

        var hash    = HashRefreshToken(refreshToken);
        var stored  = await _db.GetRefreshTokenByHashAsync(hash, ct).ConfigureAwait(false);

        if (stored is null || stored.IsRevoked || stored.ExpiresAt < DateTime.UtcNow)
            return new RefreshResult(false, null, null, 0, "Invalid or expired refresh token.");

        var user = await _db.GetUserByIdAsync(stored.UserId, ct).ConfigureAwait(false);
        if (user is null || !user.IsActive)
            return new RefreshResult(false, null, null, 0, "Account not found or disabled.");

        // Rotate — revoke old, issue new pair
        await _db.RevokeRefreshTokenAsync(hash, ct).ConfigureAwait(false);
        var (access, refreshRaw, _) = await IssueTokensAsync(user, ct).ConfigureAwait(false);
        _log.LogInformation("Token refreshed: user={UserId}", user.Id);
        return new RefreshResult(true, access, refreshRaw, AccessTokenMinutes * 60, null);
    }

    public async Task LogoutAsync(string? refreshToken, string userId, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(refreshToken))
            await _db.RevokeRefreshTokenAsync(HashRefreshToken(refreshToken), ct).ConfigureAwait(false);
        else
            await _db.RevokeUserRefreshTokensAsync(userId, ct).ConfigureAwait(false);

        _log.LogInformation("Admin logout: user={UserId}", userId);
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private async Task<(string AccessToken, string RefreshRaw, string RefreshHash)> IssueTokensAsync(
        AdminUser user, CancellationToken ct)
    {
        var state  = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        var secret = state.JwtSecret
            ?? _config["AdminAuth:JwtSecret"]
            ?? throw new InvalidOperationException("JwtSecret not configured.");

        var access  = CreateJwt(user, secret);
        var (raw, hash) = GenerateRefreshToken();

        var token = new AdminRefreshToken
        {
            Id        = Guid.NewGuid().ToString(),
            UserId    = user.Id,
            TokenHash = hash,
            ExpiresAt = DateTime.UtcNow.AddDays(RefreshTokenDays),
            IsRevoked = false,
        };
        await _db.SaveRefreshTokenAsync(token, ct).ConfigureAwait(false);
        await _db.PurgeExpiredRefreshTokensAsync(ct).ConfigureAwait(false);

        return (access, raw, hash);
    }

    private static string CreateJwt(AdminUser user, string secret)
    {
        var key    = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(secret));
        var creds  = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub,   user.Id),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Name,               user.DisplayName),
            new Claim(ClaimTypes.Role,               user.Role),
            new Claim(JwtRegisteredClaimNames.Jti,   Guid.NewGuid().ToString()),
        };
        var token = new JwtSecurityToken(
            issuer:   "beep-admin",
            audience: "beep-admin",
            claims:   claims,
            expires:  DateTime.UtcNow.AddMinutes(AccessTokenMinutes),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static (string Raw, string Hash) GenerateRefreshToken()
    {
        var raw  = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var hash = HashRefreshToken(raw);
        return (raw, hash);
    }

    private static string HashRefreshToken(string raw)
    {
        var bytes = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static LoginResult Fail(string error) => new(false, null, null, 0, error);
}
