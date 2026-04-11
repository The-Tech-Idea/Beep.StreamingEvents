using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record ApiKeyDto
{
    public string                KeyId       { get; init; } = string.Empty;
    public string                Description { get; init; } = string.Empty;
    public string                Status      { get; init; } = "Active";
    public IReadOnlyList<string> Scopes      { get; init; } = [];
    public string?               TenantScope { get; init; }
    public DateTimeOffset        CreatedAt   { get; init; }
    public DateTimeOffset?       ExpiresAt   { get; init; }
}
