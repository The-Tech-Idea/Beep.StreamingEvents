using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Encryption;

public partial class EncryptionPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private string _newKeyId = string.Empty;
    private string _topicName = string.Empty;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<string> _keys = [];
    private string? _selectedTopic;
    private TopicEncryptionConfig? _topicConfig;

    // Topic config editing fields
    private bool _cfgEnabled;
    private string _cfgKeyId = string.Empty;
    private string _cfgAlgorithm = "AES-256-GCM";

    protected override async Task OnInitializedAsync()
    {
        await LoadKeysAsync();
    }

    // ── Keys ─────────────────────────────────────────────────────────────────

    private Task RefreshKeys() => LoadKeysAsync();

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
        var result = await AdminClient.DeleteEncryptionKeyAsync(keyId);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete encryption key";
            return;
        }

        Snackbar.Add("Encryption key deleted.", Severity.Warning);
        await LoadKeysAsync();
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
}
