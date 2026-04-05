using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Storage;

public sealed partial class ProviderConfigPanel
{
    [Parameter, EditorRequired] public StorageProviderDto? Provider { get; set; }

    private Dictionary<string, string> _localConfig = new();

    protected override void OnParametersSet()
    {
        if (Provider?.Config is not null)
            _localConfig = Provider.Config.ToDictionary(k => k.Key, v => v.Value);
    }

    private void SaveConfig()
    {
        // In a real implementation dispatch UpdateStorageProviderConfigCommand
        // For now the local state is updated; no-op without a backend endpoint
    }
}
