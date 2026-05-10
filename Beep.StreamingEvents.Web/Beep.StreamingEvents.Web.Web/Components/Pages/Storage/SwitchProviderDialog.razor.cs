using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class SwitchProviderDialog
{
    [Parameter, EditorRequired] public string CurrentProviderId { get; set; } = string.Empty;
    [Parameter, EditorRequired] public IReadOnlyList<StorageProviderDto> Providers { get; set; } = [];
    [Parameter, EditorRequired] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private string _targetId = string.Empty;
    private bool _graceful = true;
    private bool _isSaving;
    private string? _error;

    private Task Cancel() => OnClose.InvokeAsync(false);

    private async Task Submit()
    {
        if (string.IsNullOrEmpty(_targetId)) return;

        _isSaving = true;
        _error = null;

        try
        {
            var result = await AdminClient.SwitchStorageProviderAsync(new SwitchStorageProviderViewModel
            {
                ProviderName = _targetId,
                GracefulShutdown = _graceful,
            }).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to switch storage provider";
                return;
            }

            await OnClose.InvokeAsync(true).ConfigureAwait(false);
        }
        finally
        {
            _isSaving = false;
        }
    }
}
