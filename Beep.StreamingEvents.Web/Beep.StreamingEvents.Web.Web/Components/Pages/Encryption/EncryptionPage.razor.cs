using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Encryption;

public partial class EncryptionPage
{
    private static readonly IReadOnlyList<TableExportColumn<string>> _keyExportColumns =
        EncryptionColumnRegistry.KeyColumns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _newKeyId = string.Empty;
    private string _topicName = string.Empty;
    private string _keySearchText = string.Empty;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private int _activeTabIndex;
    private IReadOnlyList<string> _keys = [];
    private string? _selectedTopic;
    private TopicEncryptionConfig? _topicConfig;
    private string TopicConfigStatus => _topicConfig is null ? "Not loaded" : _topicConfig.Enabled ? "Enabled" : "Disabled";
    private string SelectedTopicLabel => _selectedTopic ?? "—";

    private IReadOnlyList<string> FilteredKeys => _keys
        .Where(MatchesKeyFilters)
        .ToList();

    private string KeysEmptyStateMessage => _keys.Count == 0
        ? "No encryption keys."
        : "No encryption keys match the current filters.";

    // Topic config editing fields
    private bool _cfgEnabled;
    private string _cfgKeyId = string.Empty;
    private string _cfgAlgorithm = "AES-256-GCM";

    protected override async Task OnInitializedAsync()
    {
        await LoadKeysAsync();
    }

    private void OnTabChanged(int index)
    {
        _activeTabIndex = index;
    }

    // ── Keys ─────────────────────────────────────────────────────────────────

    private Task RefreshKeys() => LoadKeysAsync();

    private Task ReloadActiveViewAsync() =>
        _activeTabIndex == 0 ? LoadKeysAsync() : LookupTopicConfig();

    private async Task GenerateKey()
    {
        if (string.IsNullOrWhiteSpace(_newKeyId))
            return;

        var keyId = _newKeyId.Trim();
        var result = await AdminClient.GenerateEncryptionKeyAsync(keyId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to generate encryption key";
            return;
        }

        _newKeyId = string.Empty;
        Snackbar.Add("Encryption key generated.", Severity.Success);
        await LoadKeysAsync();
    }

    private async Task RotateKey(string keyId)
    {
        var result = await AdminClient.RotateEncryptionKeyAsync(keyId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to rotate encryption key";
            return;
        }

        Snackbar.Add("Encryption key rotated.", Severity.Info);
    }

    private async Task DeleteKey(string keyId)
    {
        if (string.IsNullOrWhiteSpace(keyId))
            return;

        var trimmedKeyId = keyId.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Encryption Key",
            $"Are you sure you want to delete encryption key '{trimmedKeyId}'?",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteEncryptionKeyAsync(trimmedKeyId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete encryption key";
            return;
        }

        Snackbar.Add("Encryption key deleted.", Severity.Warning);
        await LoadKeysAsync();
    }

    private Task ExportKeysCsvAsync()
        => ExportKeysAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _keyExportColumns),
            count => $"Exported {count} filtered encryption key(s) as CSV.");

    private Task ExportKeysJsonAsync()
        => ExportKeysAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _keyExportColumns),
            count => $"Exported {count} filtered encryption key(s) as JSON.");

    private async Task ExportKeysAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<string>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredKeys;
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("encryption-keys", extension);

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

    // ── Topic Config ─────────────────────────────────────────────────────────

    private async Task LookupTopicConfig()
    {
        if (string.IsNullOrWhiteSpace(_topicName))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var topic = _topicName.Trim();
            var result = await AdminClient.GetTopicEncryptionConfigAsync(topic);
            if (!result.IsSuccess || result.Value is null)
            {
                _selectedTopic = null;
                _topicConfig = null;
                _error = result.ErrorMessage ?? "Failed to load topic encryption config";
                return;
            }

            _selectedTopic = topic;
            _topicConfig = result.Value;
            _cfgEnabled = result.Value.Enabled;
            _cfgKeyId = result.Value.KeyId;
            _cfgAlgorithm = result.Value.Algorithm;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task SaveTopicConfig()
    {
        if (string.IsNullOrWhiteSpace(_selectedTopic))
            return;

        var config = new TopicEncryptionConfig
        {
            Enabled = _cfgEnabled,
            KeyId = _cfgKeyId,
            Algorithm = _cfgAlgorithm
        };

        var result = await AdminClient.SetTopicEncryptionConfigAsync(_selectedTopic, config);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to save topic encryption config";
            return;
        }

        _topicConfig = config;
        Snackbar.Add("Topic encryption settings saved.", Severity.Success);
    }

    private async Task LoadKeysAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListEncryptionKeysAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _keys = [];
                _error = result.ErrorMessage ?? "Failed to load encryption keys";
                return;
            }

            _keys = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private bool MatchesKeyFilters(string keyId)
        => string.IsNullOrWhiteSpace(_keySearchText)
            || keyId.Contains(_keySearchText, StringComparison.OrdinalIgnoreCase);
}
