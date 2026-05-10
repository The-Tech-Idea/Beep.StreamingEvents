using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class CreateTopicDialog
{
    private const string DefaultCleanupPolicyValue = "cluster-default";
    private const string DeleteCleanupPolicyValue = "delete";
    private const string CompactCleanupPolicyValue = "compact";

    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm?            _form;
    private TopicCreateViewModel Model { get; set; } = new();
    private ClusterConfigDto? _clusterDefaults;
    private bool _isSubmitting;
    private string? _error;
    private string _cleanupPolicy = DefaultCleanupPolicyValue;
    private bool IsSubmitting => _isSubmitting;
    private string PartitionCountHelperText => _clusterDefaults is null
        ? "Leave blank to use the cluster default."
        : $"Leave blank to use the cluster default: {_clusterDefaults.DefaultPartitionCount}.";
    private string ReplicationFactorHelperText => _clusterDefaults is null
        ? "Leave blank to use the cluster default."
        : $"Leave blank to use the cluster default: {_clusterDefaults.DefaultTopicReplicationFactor}.";
    private string RetentionHelperText => _clusterDefaults is null
        ? "Leave blank to use the cluster default; use -1 for infinite retention."
        : $"Leave blank to use the cluster default ({_clusterDefaults.DefaultTopicRetentionPeriod}); use -1 for infinite retention.";
    private string CleanupPolicyHelperText => _clusterDefaults is null
        ? "Choose delete or compact, or leave this on the cluster default."
        : $"Choose delete or compact, or leave this on the cluster default ({GetCleanupPolicyLabel(_clusterDefaults.DefaultTopicIsCompacted)}).";

    private List<string> _configKeys   = [];
    private List<string> _configValues = [];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var clusterDefaultsResult = await AdminClient.GetClusterConfigAsync().ConfigureAwait(false);
            if (clusterDefaultsResult.IsSuccess && clusterDefaultsResult.Value is not null)
                _clusterDefaults = clusterDefaultsResult.Value;
        }
        catch
        {
            _clusterDefaults = null;
        }
    }

    private void AddConfigRow()
    {
        _configKeys.Add(string.Empty);
        _configValues.Add(string.Empty);
    }

    private void RemoveConfigRow(int idx)
    {
        _configKeys.RemoveAt(idx);
        _configValues.RemoveAt(idx);
    }

    private void UpdateConfigKey(int idx, string value)   => _configKeys[idx]   = value;
    private void UpdateConfigValue(int idx, string value) => _configValues[idx] = value;

    private static string? ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Topic name is required.";
        if (name.Contains(' '))              return "Topic name must not contain spaces.";
        return null;
    }

    private async Task Submit()
    {
        if (_form is null) return;
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_form.IsValid) return;

        Model.IsCompacted = _cleanupPolicy switch
        {
            CompactCleanupPolicyValue => true,
            DeleteCleanupPolicyValue => false,
            _ => null,
        };

        Model.Config.Clear();
        for (var i = 0; i < _configKeys.Count; i++)
        {
            var key = _configKeys[i].Trim();
            if (!string.IsNullOrEmpty(key))
                Model.Config[key] = _configValues[i];
        }

        _isSubmitting = true;
        _error = null;

        try
        {
            var result = await AdminClient.CreateTopicAsync(Model).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                var createdTopicName = string.IsNullOrWhiteSpace(Model.TopicName)
                    ? result.Value?.Name
                    : Model.TopicName.Trim();

                MudDialog.Close(DialogResult.Ok(createdTopicName));
                return;
            }

            _error = result.ErrorMessage ?? "Failed to create topic";
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();

    private static string GetCleanupPolicyLabel(bool isCompacted)
        => isCompacted ? "compact" : "delete";
}
