using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record GenerateApiKeyResultDto
{
    public string                KeyId       { get; init; } = string.Empty;
    public string                PlainKey    { get; init; } = string.Empty;
    public string                Description { get; init; } = string.Empty;
    public IReadOnlyList<string> Scopes      { get; init; } = [];
    public DateTimeOffset?       ExpiresAt   { get; init; }
}
