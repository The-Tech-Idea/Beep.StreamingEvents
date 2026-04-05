using Microsoft.AspNetCore.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class ApiKeysPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showGenerate;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<ApiKeyDto> _apiKeys = [];

    protected override async Task OnInitializedAsync()
    {
        await LoadApiKeysAsync();
    }

    private async Task LoadApiKeysAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetApiKeysAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _apiKeys = [];
                _error = result.ErrorMessage ?? "Failed to load API keys";
                return;
            }

            _apiKeys = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OpenGenerate() => _showGenerate = true;

    private async Task CloseGenerate(bool saved)
    {
        _showGenerate = false;
        if (saved)
        {
            Snackbar.Add("API key generated.", Severity.Success);
            await LoadApiKeysAsync();
        }
    }

    private async Task Revoke(string keyId)
    {
        var result = await AdminClient.RevokeApiKeyAsync(keyId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to revoke API key";
            return;
        }

        Snackbar.Add("API key revoked.", Severity.Info);
        await LoadApiKeysAsync();
    }

    private static MudBlazor.Color StatusColor(string status) => status switch
    {
        "Active" => MudBlazor.Color.Success,
        "Expired" => MudBlazor.Color.Warning,
        "Revoked" => MudBlazor.Color.Error,
        _ => MudBlazor.Color.Default,
    };
}
