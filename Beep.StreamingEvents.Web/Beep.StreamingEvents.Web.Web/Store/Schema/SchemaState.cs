using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Schema;

[FeatureState]
public sealed record SchemaState
{
    public bool                      IsLoading      { get; init; } = false;
    public bool                      IsRegistering  { get; init; } = false;
    public string?                   Error          { get; init; }
    public PagedResult<SchemaDto>?   Items          { get; init; }
    public SchemaDto?                SelectedSchema { get; init; }
    public SchemaValidationResultDto? ValidationResult { get; init; }
    public IReadOnlyList<SchemaCompatAlertViewModel> CompatAlerts { get; init; } = [];
}
