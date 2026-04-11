using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record AuthConfigDto
{
    public string      Mode               { get; set; } = AuthMode.Disabled;
    public string?     Authority          { get; set; }
    public string?     Audience           { get; set; }
    public string?     ClientId           { get; set; }
    public string?     Issuer             { get; set; }
    public List<string> Scopes            { get; set; } = [];
    public int         TokenExpiryMinutes { get; set; } = 60;
    /// <summary>OIDC-specific configuration. Populated when Mode is "OIDC".</summary>
    public OidcConfig? Oidc               { get; set; }
}
