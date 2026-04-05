using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Tenants;

[FeatureState]
public sealed record TenantsState
{
    public bool                      IsLoading  { get; init; } = false;
    public bool                      IsSaving   { get; init; } = false;
    public string?                   Error      { get; init; }
    public PagedResult<TenantDto>?   Items      { get; init; }
    public TenantDto?                Selected   { get; init; }
}
