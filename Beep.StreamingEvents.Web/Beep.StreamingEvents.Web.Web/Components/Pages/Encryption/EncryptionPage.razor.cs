using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Encryption;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Encryption;

public partial class EncryptionPage
{
    private static readonly IReadOnlyList<TableExportColumn<string>> _keyExportColumns =
        EncryptionColumnRegistry.KeyColumns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Encryption();

    [Inject] private IEncryptionPageService PageService { get; set; } = default!;
    [Inject] private IEncryptionWorkflowDomainService WorkflowService { get; set; } = default!;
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
    private string TopicConfigStatus => WorkflowService.GetTopicConfigStatus(_topicConfig);
    private string SelectedTopicLabel => WorkflowService.GetSelectedTopicLabel(_selectedTopic);

    private IReadOnlyList<string> FilteredKeys => WorkflowService.FilterKeys(_keys, _keySearchText);

    private string KeysEmptyStateMessage => WorkflowService.GetKeysEmptyStateMessage(_keys.Count, FilteredKeys.Count);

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
        var keyId = WorkflowService.NormalizeKeyId(_newKeyId);
        if (string.IsNullOrWhiteSpace(keyId))
            return;

        var result = await PageService.GenerateKeyAsync(keyId).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _error = result.ErrorMessage;
            return;
        }

        _newKeyId = string.Empty;
        Snackbar.Add("Encryption key generated.", Severity.Success);
        await LoadKeysAsync().ConfigureAwait(false);
    }

    private async Task RotateKey(string keyId)
    {
        var result = await PageService.RotateKeyAsync(keyId).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _error = result.ErrorMessage;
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

        var result = await PageService.DeleteKeyAsync(trimmedKeyId).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _error = result.ErrorMessage;
            return;
        }

        Snackbar.Add("Encryption key deleted.", Severity.Warning);
        await LoadKeysAsync().ConfigureAwait(false);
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
        var topic = WorkflowService.NormalizeTopicName(_topicName);
        if (string.IsNullOrWhiteSpace(topic))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await PageService.LoadTopicConfigAsync(topic).ConfigureAwait(false);
            if (!result.Succeeded || result.Config is null)
            {
                _selectedTopic = null;
                _topicConfig = null;
                _error = result.ErrorMessage;
                return;
            }

            _selectedTopic = result.SelectedTopic;
            _topicConfig = result.Config;
            _cfgEnabled = result.Config.Enabled;
            _cfgKeyId = result.Config.KeyId;
            _cfgAlgorithm = result.Config.Algorithm;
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

        var config = WorkflowService.BuildTopicConfig(_cfgEnabled, _cfgKeyId, _cfgAlgorithm);

        var result = await PageService.SaveTopicConfigAsync(_selectedTopic, config).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _error = result.ErrorMessage;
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
            var result = await PageService.LoadKeysAsync().ConfigureAwait(false);
            _keys = result.Keys;
            _error = result.ErrorMessage;
        }
        finally
        {
            _isLoading = false;
        }
    }
}
