using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Auth;

/// <summary>
/// Reads the X-Api-Key header, validates it against IApiKeyStore,
/// and populates a ClaimsPrincipal with the key's scopes and tenant.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyStore apiKeyStore)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationOptions.SchemeHeader, out var keyValues))
            return AuthenticateResult.NoResult();

        var rawKey = keyValues.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(rawKey))
            return AuthenticateResult.NoResult();

        var record = await apiKeyStore.ValidateAsync(rawKey, Context.RequestAborted).ConfigureAwait(false);
        if (record is null)
            return AuthenticateResult.Fail("Invalid or revoked API key");

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name,           record.KeyId),
            new(ClaimTypes.AuthenticationMethod, ApiKeyAuthenticationOptions.SchemeName),
            new("tenant",                  record.TenantScope),
        };

        foreach (var scope in record.Scopes)
            claims.Add(new Claim("scope", scope));

        // Map scopes to roles for policy evaluation
        if (record.Scopes.Contains("Admin"))
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        else if (record.Scopes.Contains("Write"))
        {
            claims.Add(new Claim(ClaimTypes.Role, "Producer"));
            claims.Add(new Claim(ClaimTypes.Role, "Consumer"));
        }
        else if (record.Scopes.Contains("Read"))
        {
            claims.Add(new Claim(ClaimTypes.Role, "Consumer"));
            claims.Add(new Claim(ClaimTypes.Role, "Viewer"));
        }

        var identity  = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket    = new AuthenticationTicket(principal, Scheme.Name);
        return AuthenticateResult.Success(ticket);
    }
}
