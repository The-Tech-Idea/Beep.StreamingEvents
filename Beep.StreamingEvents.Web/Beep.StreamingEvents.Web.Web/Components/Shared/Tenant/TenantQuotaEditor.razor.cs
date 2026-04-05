using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Tenants;
using Fluxor;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Tenant;

public sealed partial class TenantQuotaEditor
{
    [Parameter, EditorRequired] public TenantDto Tenant { get; set; } = default!;

    [Inject] private IDispatcher Dispatcher { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private TenantCreateViewModel _vm = new();
    private bool _dirty;

    protected override void OnParametersSet()
    {
        _vm = new TenantCreateViewModel
        {
            TenantId   = Tenant.TenantId,
            Name = Tenant.Name,
            Namespace  = Tenant.Namespace
        };
        _dirty = false;
    }

    private void ApplyPreset(PresetSize size)
    {
        (_vm.MaxPublishRatePerSecond,
         _vm.MaxConsumeRatePerSecond,
         _vm.MaxTopicsAllowed,
         _vm.MaxConcurrentConsumers,
         _vm.MaxChannelCapacityPerTopic,
         _vm.MessageSizeLimitBytes) = size switch
        {
            PresetSize.Small  => (100,   100,   10,  20,  1_000, 65_536),
            PresetSize.Medium => (1_000, 1_000, 50,  100, 5_000, 524_288),
            _                 => (5_000, 5_000, 200, 500, 10_000, 1_048_576)
        };
        _dirty = true;
    }

    private void SaveQuota()
    {
        Dispatcher.Dispatch(new UpdateTenantAction(Tenant.TenantId, _vm));
        Snackbar.Add("Quotas updated.", Severity.Success);
        _dirty = false;
    }

    private static MudBlazor.Color ThroughputColor(double pct) =>
        pct >= 90 ? MudBlazor.Color.Error :
        pct >= 70 ? MudBlazor.Color.Warning :
        MudBlazor.Color.Success;

    private static string FormatBytes(long bytes) =>
        bytes >= 1_048_576 ? $"{bytes / 1_048_576.0:F1} MB/s" :
        bytes >= 1_024     ? $"{bytes / 1_024.0:F1} KB/s" :
        $"{bytes} B/s";
}

internal enum PresetSize { Small, Medium, Large }
