using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Fluxor;
using System.Collections.Immutable;

namespace Beep.StreamingEvents.Web.Web.Store.Security;

[FeatureState]
public sealed record SecurityState
{
    public bool                              IsLoading          { get; init; } = false;
    public string?                           Error              { get; init; }
    public AuthConfigDto?                    AuthConfig         { get; init; }
    public bool?                             AuthTestResult     { get; init; }
    public string?                           AuthTestError      { get; init; }
    public ImmutableList<UserAssignmentDto>  Users              { get; init; } = ImmutableList<UserAssignmentDto>.Empty;
    public ImmutableList<ApiKeyDto>          ApiKeys            { get; init; } = ImmutableList<ApiKeyDto>.Empty;
    public string?                           GeneratedApiKey    { get; init; }
    public string?                           GeneratedApiKeyId  { get; init; }
    public ImmutableList<AuditLogEntryDto>   AuditLog           { get; init; } = ImmutableList<AuditLogEntryDto>.Empty;
    public int                               AuditLogTotalCount { get; init; }
    public int                               AuditPage          { get; init; } = 1;
}
