using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

/// <summary>Per-key record returned by <see cref="IApiKeyStore.ValidateAsync"/>.</summary>
public sealed record ApiKeyRecord
{
    public required string   KeyId       { get; init; }
    public required string[] Scopes      { get; init; }
    public required string   TenantScope { get; init; }
    public DateTimeOffset?   ExpiresAt   { get; init; }
}
