using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public partial class RegisterNodeDialog
{
    [Parameter] public NodeSummaryDto? ExistingNode { get; set; }

    [CascadingParameter] private IMudDialogInstance MudDialog   { get; set; } = default!;
    [Inject]             private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm           _form             = default!;
    private readonly NodeSpec _spec             = new() { Role = "Broker", StorageProvider = "memory", ReplicationFactor = 1 };
    private string            _clusterSeedsText = string.Empty;
    private string            _fileDataDir      = "./beep-data";
    private string            _storageConnectionString = string.Empty;
    private BeepStreamConfigFile? _loadedConfig;
    private bool              _isBusy;
    private string?           _error;

    private bool IsEditMode => ExistingNode is not null;
    private string SelectedRole => string.IsNullOrWhiteSpace(_spec.Role) ? "Broker" : _spec.Role.Trim();
    private string SelectedRoleTitle => SelectedRole switch
    {
        "ControllerBroker" => "ControllerBroker",
        "Observer" => "Observer",
        _ => "Broker"
    };
    private string SelectedRoleDescription => SelectedRole switch
    {
        "ControllerBroker" => "owns cluster control-plane work such as topology, partition planning, and leader-facing admin flows while also being allowed to host partitions.",
        "Observer" => "stays attached for passive, read-only, or monitoring workloads and should not be treated as the primary write target.",
        _ => "handles normal data-plane traffic and partition hosting without acting as the cluster controller."
    };
    private string SelectedStorageProvider => string.IsNullOrWhiteSpace(_spec.StorageProvider)
        ? "memory"
        : _spec.StorageProvider.Trim().ToLowerInvariant();
    private bool UsesDataDirectory => SelectedStorageProvider == "file";
    private bool UsesConnectionString => SelectedStorageProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";

    protected override async Task OnInitializedAsync()
    {
        if (ExistingNode is null)
            return;

        ApplyNodeSummary(ExistingNode);

        var result = await AdminClient.AdminGetNodeConfigAsync(ExistingNode.NodeId);
        if (result.IsSuccess && result.Value is not null)
        {
            _loadedConfig = result.Value.Clone();
            ApplyConfig(_loadedConfig);
        }
    }

    private async Task Submit()
    {
        await _form.ValidateAsync();
        if (!_form.IsValid)
            return;

        _error = null;
        NormalizeSpec();

        _isBusy = true;
        try
        {
            var result = IsEditMode
                ? await UpdateExistingNodeAsync()
                : await CreateNodeAsync();

            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? (IsEditMode ? "Failed to update node." : "Failed to register node.");
                return;
            }

            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();

    private async Task<OperationResult<NodeAdminResult>> UpdateExistingNodeAsync()
    {
        var nodeId = ExistingNode!.NodeId;
        var baseSpec = new NodeSpec
        {
            NodeId = nodeId,
            Role = _spec.Role,
            Url = _spec.Url,
            Port = _spec.Port,
            Label = _spec.Label,
            LeaderUrl = _spec.LeaderUrl,
            StorageProvider = string.Empty,
            StorageConfig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            ClusterSeeds = null,
            ReplicationFactor = 1,
        };

        var updateResult = await AdminClient.AdminUpdateNodeAsync(nodeId, baseSpec);
        if (!updateResult.IsSuccess)
            return updateResult;

        return await AdminClient.AdminSaveNodeConfigAsync(nodeId, BuildConfigForPersistence(nodeId));
    }

    private async Task<OperationResult<NodeAdminResult>> CreateNodeAsync()
    {
        var registerResult = await AdminClient.AdminRegisterNodeAsync(_spec);
        if (!registerResult.IsSuccess)
            return registerResult;

        var nodeId = registerResult.Value?.NodeId ?? _spec.NodeId;
        return await AdminClient.AdminSaveNodeConfigAsync(nodeId, BuildConfigForPersistence(nodeId));
    }

    private void ApplyNodeSummary(NodeSummaryDto node)
    {
        _spec.NodeId = node.NodeId;
        _spec.ClusterId = node.ClusterId;
        _spec.Role = string.IsNullOrWhiteSpace(node.Role) ? "Broker" : node.Role;
        _spec.Url = string.IsNullOrWhiteSpace(node.Url) ? NodeConfigPersistence.BuildUrl(node.Host, node.Port) : node.Url;
        _spec.Port = node.Port;
        _spec.Label = node.Label;
        _spec.LeaderUrl = node.LeaderUrl;
    }

    private void ApplyConfig(BeepStreamConfigFile config)
    {
        var clusterId = config.GetString("cluster.id");
        _spec.ClusterId = string.IsNullOrWhiteSpace(clusterId)
            ? _spec.ClusterId
            : clusterId;

        var role = config.GetString("node.role");
        _spec.Role = string.IsNullOrWhiteSpace(role)
            ? _spec.Role
            : role;

        _spec.Port = config.GetInt("node.metrics.port", _spec.Port > 0 ? _spec.Port : config.GetInt("http.port"));
        var storageProvider = config.GetString("storage.provider");
        _spec.StorageProvider = string.IsNullOrWhiteSpace(storageProvider)
            ? _spec.StorageProvider
            : storageProvider;
        _spec.ReplicationFactor = config.GetInt("cluster.replication.factor", _spec.ReplicationFactor);
        _spec.StorageConfig = NodeConfigPersistence.BuildStorageConfig(config, _spec.StorageProvider);
        ApplyStorageFields(_spec.StorageConfig);
        _spec.ClusterSeeds = config.GetStringList("cluster.seeds");
        _clusterSeedsText = _spec.ClusterSeeds.Length == 0 ? string.Empty : string.Join(", ", _spec.ClusterSeeds);

        if (string.IsNullOrWhiteSpace(_spec.Url))
            _spec.Url = NodeConfigPersistence.BuildUrl(ExistingNode?.Host, _spec.Port);
    }

    private void NormalizeSpec()
    {
        _spec.Url = _spec.Url.Trim().TrimEnd('/');
        _spec.ClusterId = string.IsNullOrWhiteSpace(_spec.ClusterId) ? null : _spec.ClusterId.Trim();
        _spec.Label = string.IsNullOrWhiteSpace(_spec.Label) ? null : _spec.Label.Trim();
        _spec.LeaderUrl = SelectedRole.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase)
            ? null
            : string.IsNullOrWhiteSpace(_spec.LeaderUrl)
            ? null
            : _spec.LeaderUrl.Trim().TrimEnd('/');
        _spec.StorageProvider = SelectedStorageProvider;
        _spec.StorageConfig = NodeConfigPersistence.BuildStorageConfig(_spec.StorageProvider, _fileDataDir, _storageConnectionString);
        _spec.ClusterSeeds = string.IsNullOrWhiteSpace(_clusterSeedsText)
            ? Array.Empty<string>()
            : _clusterSeedsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private BeepStreamConfigFile BuildConfigForPersistence(string nodeId)
        => NodeConfigPersistence.BuildConfigForPersistence(nodeId, _spec, _loadedConfig, _fileDataDir, _storageConnectionString);

    private void ApplyStorageFields(IReadOnlyDictionary<string, string> storageConfig)
    {
        var fields = NodeConfigPersistence.ReadStorageFields(storageConfig);
        _fileDataDir = fields.FileDataDir;
        _storageConnectionString = fields.StorageConnectionString;
    }

    private bool HasAdvancedDialogSettings()
        => RemoteNodeConfigEditScope.HasUnmanagedKeys(_loadedConfig, RemoteNodeConfigEditScope.DialogManagedKeys);

    private string GetDialogEditWarning()
        => RemoteNodeConfigEditScope.BuildWarningMessage(
            _loadedConfig,
            RemoteNodeConfigEditScope.DialogManagedKeys,
            "This dialog only manages role, port, storage, and cluster basics for a registered node record.");
}
