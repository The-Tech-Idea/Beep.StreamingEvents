using System.Linq;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Admin;

public sealed partial class AdminOverview : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.AdminWorkspace();

    private bool _isLoading;
    private string? _error;
    private int _tenantCount;
    private int _storageProviderCount;
    private int _activeApiKeyCount;
    private int _encryptionKeyCount;

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;
        var successfulSummaryCount = 0;

        try
        {
            var tenantsTask = AdminClient.GetTenantsAsync(page: 1, pageSize: 100);
            var storageProvidersTask = AdminClient.GetStorageProvidersAsync();
            var apiKeysTask = AdminClient.GetApiKeysAsync();
            var encryptionKeysTask = AdminClient.ListEncryptionKeysAsync();

            await Task.WhenAll(tenantsTask, storageProvidersTask, apiKeysTask, encryptionKeysTask).ConfigureAwait(false);

            var tenantsResult = await tenantsTask.ConfigureAwait(false);
            if (!tenantsResult.IsSuccess || tenantsResult.Value is null)
            {
                _tenantCount = 0;
            }
            else
            {
                _tenantCount = tenantsResult.Value.TotalCount;
                successfulSummaryCount++;
            }

            var storageProvidersResult = await storageProvidersTask.ConfigureAwait(false);
            if (!storageProvidersResult.IsSuccess || storageProvidersResult.Value is null)
            {
                _storageProviderCount = 0;
            }
            else
            {
                _storageProviderCount = storageProvidersResult.Value.Count;
                successfulSummaryCount++;
            }

            var apiKeysResult = await apiKeysTask.ConfigureAwait(false);
            if (!apiKeysResult.IsSuccess || apiKeysResult.Value is null)
            {
                _activeApiKeyCount = 0;
            }
            else
            {
                _activeApiKeyCount = apiKeysResult.Value.Count(key => string.Equals(key.Status, "Active", StringComparison.OrdinalIgnoreCase));
                successfulSummaryCount++;
            }

            var encryptionKeysResult = await encryptionKeysTask.ConfigureAwait(false);
            if (!encryptionKeysResult.IsSuccess || encryptionKeysResult.Value is null)
            {
                _encryptionKeyCount = 0;
            }
            else
            {
                _encryptionKeyCount = encryptionKeysResult.Value.Count;
                successfulSummaryCount++;
            }

            if (successfulSummaryCount == 0)
            {
                _error = tenantsResult.ErrorMessage
                    ?? storageProvidersResult.ErrorMessage
                    ?? apiKeysResult.ErrorMessage
                    ?? encryptionKeysResult.ErrorMessage
                    ?? "Governance overview data is currently unavailable.";
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _tenantCount = 0;
            _storageProviderCount = 0;
            _activeApiKeyCount = 0;
            _encryptionKeyCount = 0;
        }
        finally
        {
            _isLoading = false;
        }
    }
}