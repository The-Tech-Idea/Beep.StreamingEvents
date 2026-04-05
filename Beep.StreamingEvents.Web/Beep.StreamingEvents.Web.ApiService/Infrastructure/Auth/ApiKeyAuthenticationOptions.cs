using Microsoft.AspNetCore.Authentication;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Auth;

/// <summary>Scheme options for the X-Api-Key authentication handler.</summary>
public sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    public const string SchemeName   = "ApiKey";
    public const string SchemeHeader = "X-Api-Key";
}
