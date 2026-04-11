using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record GenerateApiKeyModel
{
    public string          Description { get; set; } = string.Empty;
    public List<string>    Scopes      { get; set; } = [];
    public string?         TenantScope { get; set; }
    public DateTimeOffset? ExpiresAt   { get; set; }
}
