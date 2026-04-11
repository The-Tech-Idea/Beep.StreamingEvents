using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record UserAssignmentDto
{
    public string                PrincipalId { get; init; } = string.Empty;
    public string                Email       { get; init; } = string.Empty;
    public IReadOnlyList<string> Roles       { get; init; } = [];
    public IReadOnlyList<string> TenantScope { get; init; } = [];
    public DateTimeOffset?       LastLoginAt { get; init; }
}
