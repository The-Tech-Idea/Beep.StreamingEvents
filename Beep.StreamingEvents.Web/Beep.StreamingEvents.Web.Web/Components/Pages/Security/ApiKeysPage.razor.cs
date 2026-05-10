using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class ApiKeysPage
{
    private static readonly IReadOnlyList<TableExportColumn<ApiKeyDto>> _apiKeyExportColumns =
        ApiKeyColumnRegistry.Columns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.SecurityApiKeys();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool _showGenerate;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private IReadOnlyList<ApiKeyDto> _apiKeys = [];
    private string _searchText = string.Empty;
    private string _statusFilter = string.Empty;

    private IReadOnlyList<ApiKeyDto> FilteredApiKeys => _apiKeys
        .Where(MatchesFilters)
        .ToList();

    private IReadOnlyList<string> AvailableStatuses => _apiKeys
        .Select(item => item.Status)
        .Where(status => !string.IsNullOrWhiteSpace(status))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private string EmptyStateMessage => _apiKeys.Count == 0
        ? "No API keys found."
        : "No API keys match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadApiKeysAsync().ConfigureAwait(false);
    }

    private async Task LoadApiKeysAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetApiKeysAsync().ConfigureAwait(false);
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
            await LoadApiKeysAsync().ConfigureAwait(false);
        }
    }

    private async Task Revoke(string keyId)
    {
        var result = await AdminClient.RevokeApiKeyAsync(keyId).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to revoke API key";
            return;
        }

        Snackbar.Add("API key revoked.", Severity.Info);
        await LoadApiKeysAsync().ConfigureAwait(false);
    }

    private Task ExportApiKeysCsvAsync()
        => ExportApiKeysAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _apiKeyExportColumns),
            count => $"Exported {count} filtered API key(s) as CSV.");

    private Task ExportApiKeysJsonAsync()
        => ExportApiKeysAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _apiKeyExportColumns),
            count => $"Exported {count} filtered API key(s) as JSON.");

    private async Task ExportApiKeysAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<ApiKeyDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredApiKeys;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("api-keys", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _isExporting = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private static MudBlazor.Color StatusColor(string status) => status switch
    {
        "Active" => MudBlazor.Color.Success,
        "Expired" => MudBlazor.Color.Warning,
        "Revoked" => MudBlazor.Color.Error,
        _ => MudBlazor.Color.Default,
    };

    private bool MatchesFilters(ApiKeyDto apiKey)
    {
        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(apiKey.Status, _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        return Contains(apiKey.KeyId, _searchText)
            || Contains(apiKey.Description, _searchText)
            || Contains(apiKey.TenantScope, _searchText)
            || Contains(apiKey.Status, _searchText)
            || apiKey.Scopes.Any(scope => Contains(scope, _searchText));
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);

    private static string FormatTimestamp(DateTimeOffset? value)
        => value.HasValue
            ? value.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)
            : "Never";
}
