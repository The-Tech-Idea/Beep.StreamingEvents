using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public sealed partial class ClusterConfig
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private List<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ClusterConfig();

    private ClusterSummaryDto? _summary;
    private List<NodeSummaryDto> _nodes = [];
    private ClusterConfigDto? _clusterConfig;
    private BeepStreamConfigFile? _sourceConfig;
    private NodeSummaryDto? _configSourceNode;
    private List<string> _distinctStorageProviders = [];
    private bool _isLoading;
    private bool _isSaving;
    private string? _error;
    private string? _configWarning;
    private string? _saveError;
    private string _draftClusterId = string.Empty;
    private int _draftReplicationFactor = 1;
    private int _draftMinInSyncReplicas = 1;
    private bool _draftEnableAutoFailover = true;
    private bool _draftAllowUncleanLeaderElection;
    private int _draftDefaultPartitionCount = 4;
    private int _draftDefaultTopicReplicationFactor = 1;
    private string _draftDefaultTopicRetentionPeriod = "7d";
    private bool _draftDefaultTopicIsCompacted;
    private long _draftStorageFileSegmentMaxBytes = 1_073_741_824;
    private int _draftStorageFileIndexInterval = 4096;

    private IReadOnlyList<KeyValuePair<string, string>> StorageRows => GetRowsByPrefix("storage.");
    private IReadOnlyList<KeyValuePair<string, string>> BackupRows => GetRowsByPrefix("backup.", "restore.");
    private string? ReadOnlyTopicMaxSizeBytes => _sourceConfig is not null &&
        _sourceConfig.Properties.TryGetValue("node.topic.max.size.bytes", out var value) &&
        !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
    private bool HasSingleStorageProvider => _distinctStorageProviders.Count == 1;
    private bool UsesFileStorage => HasSingleStorageProvider && string.Equals(_distinctStorageProviders[0], "file", StringComparison.OrdinalIgnoreCase);
    private bool CanEditFileStorageTuning => UsesFileStorage && _clusterConfig?.StorageFileSegmentMaxBytes is not null && _clusterConfig.StorageFileIndexInterval is not null;
    private string StoragePathSummary => UsesFileStorage
        ? $"Source node path: {DisplayValue(_sourceConfig?.GetString("storage.file.data.dir"))}. Other node paths remain managed per node."
        : "Provider-specific connection or path values remain managed per node.";
    private string StorageEditGuidance => _distinctStorageProviders.Count switch
    {
        0 => "No managed storage providers were reported for this cluster.",
        > 1 => "Managed nodes are using mixed storage providers, so shared storage tuning remains read-only on this page.",
        _ when !UsesFileStorage => "Only shared file-storage segment and index tuning is editable on this page. Provider and connection changes remain node-specific.",
        _ => "Shared file-storage tuning is unavailable because persisted defaults could not be resolved."
    };

    private string? EffectiveClusterId => FirstNonEmpty(_clusterConfig?.ClusterId, _summary?.ClusterId, _sourceConfig?.GetString("cluster.id"));

    private string ConfigSourceSubTitle => _configSourceNode is null
        ? _clusterConfig is null
            ? "No registered controller or broker config found"
            : $"{DisplayValue(_clusterConfig.SourceNodeRole)} • {ManagedNodeSummary}"
        : $"{_configSourceNode.Role} @ {_configSourceNode.Host}:{_configSourceNode.Port}";

    private string ManagedNodeSummary => _clusterConfig is null
        ? "No managed node configs"
        : $"{_clusterConfig.ManagedNodeCount} managed node config(s)";
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? NavConstants.Cluster : NavConstants.ClusterDetail(ClusterId);

    private int ManagedNodeLimit => Math.Max(1, _clusterConfig?.ManagedNodeCount ?? _nodes.Count);
    private string? DraftValidationError => GetDraftValidationError();
    private bool HasUnsavedChanges => _clusterConfig is not null &&
        (!string.Equals((_clusterConfig.ClusterId ?? string.Empty).Trim(), _draftClusterId.Trim(), StringComparison.Ordinal) ||
         _clusterConfig.ReplicationFactor != _draftReplicationFactor ||
         _clusterConfig.MinInSyncReplicas != _draftMinInSyncReplicas ||
         _clusterConfig.EnableAutoFailover != _draftEnableAutoFailover ||
         _clusterConfig.AllowUncleanLeaderElection != _draftAllowUncleanLeaderElection ||
         _clusterConfig.DefaultPartitionCount != _draftDefaultPartitionCount ||
         _clusterConfig.DefaultTopicReplicationFactor != _draftDefaultTopicReplicationFactor ||
         !string.Equals((_clusterConfig.DefaultTopicRetentionPeriod ?? string.Empty).Trim(), _draftDefaultTopicRetentionPeriod.Trim(), StringComparison.OrdinalIgnoreCase) ||
         _clusterConfig.DefaultTopicIsCompacted != _draftDefaultTopicIsCompacted ||
         (CanEditFileStorageTuning &&
            ((_clusterConfig.StorageFileSegmentMaxBytes ?? 1_073_741_824) != _draftStorageFileSegmentMaxBytes ||
             (_clusterConfig.StorageFileIndexInterval ?? 4096) != _draftStorageFileIndexInterval)));

    private string StorageProviderSummary => _distinctStorageProviders.Count switch
    {
        0 => "No storage providers reported",
        1 => _distinctStorageProviders[0],
        <= 3 => string.Join(", ", _distinctStorageProviders),
        _ => string.Join(", ", _distinctStorageProviders.Take(3)) + ", ..."
    };

    protected override async Task OnParametersSetAsync()
    {
        _breadcrumbs = BreadcrumbFactory.ClusterConfig(ClusterId);
        await LoadData().ConfigureAwait(false);
    }

    private async Task LoadData()
    {
        _isLoading = true;
        _error = null;
        _configWarning = null;
        _saveError = null;
        _clusterConfig = null;
        _summary = null;
        _nodes = [];
        _sourceConfig = null;
        _configSourceNode = null;
        _distinctStorageProviders = [];
        _isSaving = false;

        try
        {
            var summaryTask = AdminClient.GetClusterSummaryAsync();
            var nodesTask = AdminClient.GetNodesAsync();
            var clusterConfigTask = AdminClient.GetClusterConfigAsync();

            await Task.WhenAll(summaryTask, nodesTask, clusterConfigTask).ConfigureAwait(false);

            var summaryResult = await summaryTask.ConfigureAwait(false);
            var nodesResult = await nodesTask.ConfigureAwait(false);
            var clusterConfigResult = await clusterConfigTask.ConfigureAwait(false);
            var errors = new List<string>();

            if (summaryResult.IsSuccess && summaryResult.Value is not null)
                _summary = summaryResult.Value;
            else
                errors.Add(summaryResult.ErrorMessage ?? "Failed to load cluster summary.");

            if (nodesResult.IsSuccess && nodesResult.Value is not null)
                _nodes = nodesResult.Value.ToList();
            else
                errors.Add(nodesResult.ErrorMessage ?? "Failed to load registered nodes.");

            if (clusterConfigResult.IsSuccess && clusterConfigResult.Value is not null)
            {
                _clusterConfig = clusterConfigResult.Value;
                ResetEditableValues();
            }
            else
            {
                errors.Add(clusterConfigResult.ErrorMessage ?? "Failed to load editable cluster settings.");
            }

            _distinctStorageProviders = _nodes
                .Select(node => node.StorageProvider)
                .Where(provider => !string.IsNullOrWhiteSpace(provider))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(provider => provider, StringComparer.OrdinalIgnoreCase)
                .ToList()!;

            var sourceNodeId = FirstNonEmpty(_clusterConfig?.SourceNodeId, SelectConfigSourceNode()?.NodeId);
            _configSourceNode = ResolveConfigSourceNode();
            if (!string.IsNullOrWhiteSpace(sourceNodeId))
            {
                var configResult = await AdminClient.AdminGetNodeConfigAsync(sourceNodeId).ConfigureAwait(false);
                if (configResult.IsSuccess && configResult.Value is not null)
                {
                    _sourceConfig = configResult.Value;
                }
                else
                {
                    _configWarning = configResult.ErrorMessage ?? $"Failed to load the persisted config for source node '{sourceNodeId}'.";
                }
            }
            else
            {
                _configWarning = "No controller or broker node is available to derive cluster defaults.";
            }

            if (errors.Count > 0)
                _error = string.Join(" ", errors);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private NodeSummaryDto? ResolveConfigSourceNode()
    {
        if (_nodes.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(_clusterConfig?.SourceNodeId))
        {
            var sourceNode = _nodes.FirstOrDefault(node => string.Equals(node.NodeId, _clusterConfig.SourceNodeId, StringComparison.OrdinalIgnoreCase));
            if (sourceNode is not null)
                return sourceNode;
        }

        return SelectConfigSourceNode();
    }

    private NodeSummaryDto? SelectConfigSourceNode()
    {
        if (_nodes.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(_summary?.LeaderNodeId))
        {
            var leaderNode = _nodes.FirstOrDefault(node => string.Equals(node.NodeId, _summary.LeaderNodeId, StringComparison.OrdinalIgnoreCase));
            if (leaderNode is not null)
                return leaderNode;
        }

        return _nodes.FirstOrDefault(node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase))
            ?? _nodes[0];
    }

    private void ResetEditableValues()
    {
        if (_clusterConfig is null)
            return;

        _draftClusterId = _clusterConfig.ClusterId ?? string.Empty;
        _draftReplicationFactor = _clusterConfig.ReplicationFactor > 0 ? _clusterConfig.ReplicationFactor : 1;
        _draftMinInSyncReplicas = _clusterConfig.MinInSyncReplicas > 0 ? _clusterConfig.MinInSyncReplicas : 1;
        _draftEnableAutoFailover = _clusterConfig.EnableAutoFailover;
        _draftAllowUncleanLeaderElection = _clusterConfig.AllowUncleanLeaderElection;
        _draftDefaultPartitionCount = _clusterConfig.DefaultPartitionCount > 0 ? _clusterConfig.DefaultPartitionCount : 4;
        _draftDefaultTopicReplicationFactor = _clusterConfig.DefaultTopicReplicationFactor > 0 ? _clusterConfig.DefaultTopicReplicationFactor : 1;
        _draftDefaultTopicRetentionPeriod = string.IsNullOrWhiteSpace(_clusterConfig.DefaultTopicRetentionPeriod)
            ? "7d"
            : _clusterConfig.DefaultTopicRetentionPeriod;
        _draftDefaultTopicIsCompacted = _clusterConfig.DefaultTopicIsCompacted;
        _draftStorageFileSegmentMaxBytes = _clusterConfig.StorageFileSegmentMaxBytes ?? 1_073_741_824;
        _draftStorageFileIndexInterval = _clusterConfig.StorageFileIndexInterval ?? 4096;
        _saveError = null;
    }

    private async Task SaveClusterConfigAsync()
    {
        if (_clusterConfig is null)
            return;

        var validationError = DraftValidationError;
        if (validationError is not null)
        {
            _saveError = validationError;
            return;
        }

        _isSaving = true;
        _saveError = null;

        try
        {
            var result = await AdminClient.UpdateClusterConfigAsync(BuildClusterConfigUpdate()).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _saveError = result.ErrorMessage ?? "Failed to save cluster settings.";
                return;
            }

            Snackbar.Add($"Cluster settings saved across {result.Value.ManagedNodeCount} node config(s).", Severity.Success);
            await LoadData().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _saveError = ex.Message;
        }
        finally
        {
            _isSaving = false;
        }
    }

    private ClusterConfigUpdateDto BuildClusterConfigUpdate()
        => new()
        {
            SourceNodeId = _clusterConfig?.SourceNodeId,
            ClusterId = _draftClusterId.Trim(),
            ReplicationFactor = _draftReplicationFactor,
            MinInSyncReplicas = _draftMinInSyncReplicas,
            EnableAutoFailover = _draftEnableAutoFailover,
            AllowUncleanLeaderElection = _draftAllowUncleanLeaderElection,
            DefaultPartitionCount = _draftDefaultPartitionCount,
            DefaultTopicReplicationFactor = _draftDefaultTopicReplicationFactor,
            DefaultTopicRetentionPeriod = _draftDefaultTopicRetentionPeriod.Trim(),
            DefaultTopicIsCompacted = _draftDefaultTopicIsCompacted,
            StorageFileSegmentMaxBytes = CanEditFileStorageTuning ? _draftStorageFileSegmentMaxBytes : null,
            StorageFileIndexInterval = CanEditFileStorageTuning ? _draftStorageFileIndexInterval : null,
        };

    private string? GetDraftValidationError()
    {
        if (_clusterConfig is null)
            return null;

        if (string.IsNullOrWhiteSpace(_draftClusterId))
            return "Cluster name is required.";

        if (_draftReplicationFactor < 1)
            return "Default replication factor must be at least 1.";

        if (_draftReplicationFactor > ManagedNodeLimit)
            return $"Replication factor cannot exceed the {ManagedNodeLimit} managed node config(s) currently in scope.";

        if (_draftMinInSyncReplicas < 1)
            return "Min in-sync replicas must be at least 1.";

        if (_draftMinInSyncReplicas > _draftReplicationFactor)
            return "Min in-sync replicas cannot exceed the replication factor.";

        if (_draftDefaultPartitionCount < 1)
            return "Default partition count must be at least 1.";

        if (_draftDefaultTopicReplicationFactor < 1)
            return "Default topic replication factor must be at least 1.";

        if (_draftDefaultTopicReplicationFactor > ManagedNodeLimit)
            return $"Default topic replication factor cannot exceed the {ManagedNodeLimit} managed node config(s) currently in scope.";

        if (string.IsNullOrWhiteSpace(_draftDefaultTopicRetentionPeriod))
            return "Default topic retention period is required.";

        if (CanEditFileStorageTuning)
        {
            if (_draftStorageFileSegmentMaxBytes < 1)
                return "File segment size must be at least 1 byte.";

            if (_draftStorageFileIndexInterval < 1)
                return "File index interval must be at least 1 byte.";

            if (_draftStorageFileIndexInterval > _draftStorageFileSegmentMaxBytes)
                return "File index interval cannot exceed the file segment size.";
        }

        return null;
    }

    private IReadOnlyList<KeyValuePair<string, string>> GetExplicitRows(params string[] keys)
    {
        if (_sourceConfig is null)
            return [];

        var rows = new List<KeyValuePair<string, string>>();
        foreach (var key in keys)
        {
            if (_sourceConfig.Properties.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
                rows.Add(new KeyValuePair<string, string>(key, value));
        }

        return rows;
    }

    private IReadOnlyList<KeyValuePair<string, string>> GetRowsByPrefix(params string[] prefixes)
    {
        if (_sourceConfig is null)
            return [];

        return _sourceConfig.Properties
            .Where(property => prefixes.Any(prefix => property.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string DisplayValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private void NavigateToSourceNode()
    {
        var sourceNodeId = FirstNonEmpty(_configSourceNode?.NodeId, _clusterConfig?.SourceNodeId);
        if (string.IsNullOrWhiteSpace(sourceNodeId))
            return;

        Nav.NavigateTo(NavConstants.NodeDetail(sourceNodeId, ClusterId));
    }
}