using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// OIDC / JWT token validator that uses OpenID Connect discovery
/// and JWKS key caching for RS256/384/512 token validation.
/// </summary>
/// <remarks>
/// <para><b>P7-04 G-8 – Issuer/Audience validation:</b> <see cref="OidcConfig.ValidateIssuer"/>
/// and <see cref="OidcConfig.ValidateAudience"/> default to <c>true</c> but can be set to
/// <c>false</c> in configuration.  Disabling these in production weakens token verification
/// and should be audited.</para>
/// </remarks>
public sealed class OidcTokenValidator : ITokenValidator, IDisposable
{
    private readonly OidcConfig _config;
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _configManager;
    private readonly JwtSecurityTokenHandler _handler = new();
    private readonly HttpClient _http;

    // Caches JTI → (isActive, expiresAt) to avoid a round-trip on every request.
    private readonly ConcurrentDictionary<string, (bool IsActive, DateTimeOffset ExpiresAt)>
        _revocationCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initialises the validator.
    /// </summary>
    /// <param name="config">OIDC provider configuration.</param>
    /// <param name="http">
    /// <see cref="HttpClient"/> used for token introspection calls.
    /// Inject a shared instance via DI (e.g. registered with
    /// <c>services.AddHttpClient&lt;OidcTokenValidator&gt;()</c> or
    /// <c>services.AddSingleton&lt;HttpClient&gt;()</c>).
    /// The caller owns the lifetime of the client.
    /// </param>
    public OidcTokenValidator(OidcConfig config, HttpClient http)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _http   = http   ?? throw new ArgumentNullException(nameof(http));
        if (string.IsNullOrEmpty(config.Authority))
            throw new ArgumentException("Authority is required for OIDC validation.", nameof(config));

        string metadataAddress = config.Authority.TrimEnd('/') + "/.well-known/openid-configuration";

        _configManager = new ConfigurationManager<OpenIdConnectConfiguration>(
            metadataAddress,
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever())
        {
            AutomaticRefreshInterval = config.KeyRefreshInterval
        };
    }

    public async Task<TokenValidationResult> ValidateAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new TokenValidationResult { IsValid = false, Error = "Token is empty." };

        try
        {
            var openIdConfig = await _configManager.GetConfigurationAsync(ct).ConfigureAwait(false);

            var validationParams = new TokenValidationParameters
            {
                ValidateIssuer   = _config.ValidateIssuer,
                ValidIssuer      = _config.ValidateIssuer ? openIdConfig.Issuer : null,
                ValidateAudience = _config.ValidateAudience,
                ValidAudience    = _config.ValidateAudience ? _config.Audience : null,
                ValidateLifetime = true,
                ClockSkew        = _config.ClockSkew,
                IssuerSigningKeys = openIdConfig.SigningKeys,
                ValidateIssuerSigningKey = true
            };

            var principal = _handler.ValidateToken(token, validationParams, out var validatedToken);

            // Revocation check — runs after signature validation so we never call the
            // introspection endpoint for a structurally invalid token.
            if (_config.EnableRevocationCheck && validatedToken is JwtSecurityToken jwtToken)
            {
                var revocationResult = await CheckRevocationAsync(jwtToken, ct).ConfigureAwait(false);
                if (revocationResult is not null)
                    return revocationResult;
            }

            var roles = principal.Claims
                .Where(c => c.Type == "roles" || c.Type == System.Security.Claims.ClaimTypes.Role)
                .Select(c => c.Value)
                .ToList();

            var scopes = principal.Claims
                .Where(c => c.Type == "scp" || c.Type == "scope")
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Distinct()
                .ToList();

            var claims = new Dictionary<string, string>();
            foreach (var claim in principal.Claims)
            {
                claims.TryAdd(claim.Type, claim.Value);
            }

            return new TokenValidationResult
            {
                IsValid = true,
                Subject = principal.Identity?.Name ?? principal.FindFirst("sub")?.Value ?? string.Empty,
                Issuer  = validatedToken.Issuer ?? string.Empty,
                Roles   = roles,
                Scopes  = scopes,
                Claims  = claims
            };
        }
        catch (SecurityTokenException ex)
        {
            return new TokenValidationResult { IsValid = false, Error = ex.Message };
        }
        catch (Exception ex)
        {
            return new TokenValidationResult { IsValid = false, Error = $"Token validation failed: {ex.Message}" };
        }
    }

    // ── Revocation check ──────────────────────────────────────────────────

    private async Task<TokenValidationResult?> CheckRevocationAsync(
        JwtSecurityToken jwt, CancellationToken ct)
    {
        if (!_config.EnableRevocationCheck) return null;
        if (string.IsNullOrEmpty(_config.IntrospectionEndpoint))
            return new TokenValidationResult { IsValid = false, Error = "IntrospectionEndpoint is required when EnableRevocationCheck is true." };

        string jti = jwt.Id ?? jwt.RawData; // fall back to raw token if no jti claim

        // Check cache first
        if (_revocationCache.TryGetValue(jti, out var cached))
        {
            if (DateTimeOffset.UtcNow < cached.ExpiresAt)
                return cached.IsActive ? null : new TokenValidationResult { IsValid = false, Error = "Token has been revoked." };

            _revocationCache.TryRemove(jti, out _);
        }

        // Call introspection endpoint
        try
        {
            using var form = new System.Net.Http.FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"]         = jwt.RawData,
                ["client_id"]     = _config.ClientId,
                ["client_secret"] = _config.ClientSecret ?? string.Empty
            });

            using var response = await _http.PostAsync(_config.IntrospectionEndpoint, form, ct)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            bool isActive = doc.RootElement.TryGetProperty("active", out var activeProp)
                            && activeProp.GetBoolean();

            // Cache result; TTL = min(configured TTL, token remaining lifetime)
            var tokenExpiry    = jwt.ValidTo == DateTime.MinValue
                ? DateTimeOffset.UtcNow.Add(_config.RevocationCacheTtl)
                : new DateTimeOffset(jwt.ValidTo, TimeSpan.Zero);
            var cacheExpiry    = DateTimeOffset.UtcNow +
                TimeSpan.FromTicks(Math.Min(
                    _config.RevocationCacheTtl.Ticks,
                    (tokenExpiry - DateTimeOffset.UtcNow).Ticks));

            _revocationCache[jti] = (isActive, cacheExpiry);

            return isActive ? null : new TokenValidationResult { IsValid = false, Error = "Token has been revoked." };
        }
        catch (Exception ex)
        {
            // Fail-closed: treat introspection failure as revoked
            return new TokenValidationResult { IsValid = false, Error = $"Token revocation check failed: {ex.Message}" };
        }
    }

    public void Dispose()
    {
        // _http is injected by the caller; do not dispose it here.
        _configManager.RequestRefresh();
    }
}
