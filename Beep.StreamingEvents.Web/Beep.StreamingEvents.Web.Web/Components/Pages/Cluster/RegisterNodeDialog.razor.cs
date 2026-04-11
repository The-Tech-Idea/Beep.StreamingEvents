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

    [CascadingParameter] private MudDialogInstance MudDialog   { get; set; } = default!;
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
        await _form.Validate();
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
        _spec.Role = string.IsNullOrWhiteSpace(node.Role) ? "Broker" : node.Role;
        _spec.Url = string.IsNullOrWhiteSpace(node.Url) ? BuildUrl(node.Host, node.Port) : node.Url;
        _spec.Port = node.Port;
        _spec.Label = node.Label;
        _spec.LeaderUrl = node.LeaderUrl;
    }

    private void ApplyConfig(BeepStreamConfigFile config)
    {
        _spec.Role = config.GetString("node.role", _spec.Role) ?? _spec.Role;
        _spec.Port = config.GetInt("node.metrics.port", _spec.Port > 0 ? _spec.Port : config.GetInt("http.port"));
        _spec.StorageProvider = config.GetString("storage.provider", _spec.StorageProvider) ?? _spec.StorageProvider;
        _spec.ReplicationFactor = config.GetInt("cluster.replication.factor", _spec.ReplicationFactor);
        _spec.StorageConfig = BuildStorageConfig(config, _spec.StorageProvider);
        ApplyStorageFields(_spec.StorageConfig);
        _spec.ClusterSeeds = config.GetStringList("cluster.seeds");
        _clusterSeedsText = _spec.ClusterSeeds.Length == 0 ? string.Empty : string.Join(", ", _spec.ClusterSeeds);

        if (string.IsNullOrWhiteSpace(_spec.Url))
            _spec.Url = BuildUrl(ExistingNode?.Host, _spec.Port);
    }

    private void NormalizeSpec()
    {
        _spec.Url = _spec.Url.Trim().TrimEnd('/');
        _spec.Label = string.IsNullOrWhiteSpace(_spec.Label) ? null : _spec.Label.Trim();
        _spec.LeaderUrl = SelectedRole.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase)
            ? null
            : string.IsNullOrWhiteSpace(_spec.LeaderUrl)
            ? null
            : _spec.LeaderUrl.Trim().TrimEnd('/');
        _spec.StorageProvider = SelectedStorageProvider;
        _spec.StorageConfig = BuildStorageConfig(_spec.StorageProvider, _fileDataDir, _storageConnectionString);
        _spec.ClusterSeeds = string.IsNullOrWhiteSpace(_clusterSeedsText)
            ? Array.Empty<string>()
            : _clusterSeedsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private BeepStreamConfigFile BuildConfigForPersistence(string nodeId)
    {
        var config = _loadedConfig?.Clone() ?? new BeepStreamConfigFile();

        config.SetNormalized("nodeId", nodeId);
        config.SetNormalized("role", _spec.Role);

        if (_spec.Port > 0)
        {
            config.Set("node.metrics.port", _spec.Port);
            config.Set("http.port", _spec.Port);
            config.Set("http.enabled", true);
        }
        else
        {
            config.Remove("node.metrics.port");
            config.Remove("http.port");
            config.Remove("http.enabled");
        }

        var storageValue = UsesDataDirectory
            ? _fileDataDir
            : UsesConnectionString
                ? _storageConnectionString
                : null;
        config.SetStorageProviderConfiguration(SelectedStorageProvider, storageValue);

        if (_spec.ClusterSeeds is { Length: > 0 })
        {
            config.Set("cluster.enabled", true);
            config.Set("cluster.seeds", string.Join(",", _spec.ClusterSeeds));
            config.Set("cluster.replication.factor", Math.Max(1, _spec.ReplicationFactor));
        }
        else
        {
            config.Set("cluster.enabled", false);
            config.Remove("cluster.seeds");
            config.Remove("cluster.replication.factor");
        }

        return config;
    }

    private static Dictionary<string, string> BuildStorageConfig(BeepStreamConfigFile config, string provider)
    {
        var storage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        switch ((provider ?? "memory").ToLowerInvariant())
        {
            case "file":
                AddIfValue(storage, "dataDir", config.GetString("storage.file.data.dir"));
                break;
            case "sqlite":
                AddIfValue(storage, "connectionString", config.GetString("storage.sqlite.connection.string"));
                break;
            case "litedb":
                AddIfValue(storage, "connectionString", config.GetString("storage.litedb.connection.string"));
                break;
            case "postgres":
                AddIfValue(storage, "connectionString", config.GetString("storage.postgres.connection.string"));
                break;
            case "sqlserver":
                AddIfValue(storage, "connectionString", config.GetString("storage.sqlserver.connection.string"));
                break;
            case "redis":
                AddIfValue(storage, "connectionString", config.GetString("storage.redis.connection.string"));
                break;
        }
        return storage;
    }

    private static Dictionary<string, string> BuildStorageConfig(string provider, string fileDataDir, string connectionString)
    {
        var storage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        switch ((provider ?? "memory").ToLowerInvariant())
        {
            case "file":
                storage["dataDir"] = string.IsNullOrWhiteSpace(fileDataDir) ? "./beep-data" : fileDataDir.Trim();
                break;
            case "sqlite":
            case "litedb":
            case "postgres":
            case "sqlserver":
            case "redis":
                if (!string.IsNullOrWhiteSpace(connectionString))
                    storage["connectionString"] = connectionString.Trim();
                break;
        }

        return storage;
    }

    private void ApplyStorageFields(IReadOnlyDictionary<string, string> storageConfig)
    {
        _fileDataDir = storageConfig.TryGetValue("dataDir", out var dataDir) && !string.IsNullOrWhiteSpace(dataDir)
            ? dataDir
            : "./beep-data";
        _storageConnectionString = storageConfig.TryGetValue("connectionString", out var connectionString)
            ? connectionString
            : string.Empty;
    }

    private static void AddIfValue(IDictionary<string, string> storage, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            storage[key] = value;
    }

    private bool HasAdvancedDialogSettings()
        => RemoteNodeConfigEditScope.HasUnmanagedKeys(_loadedConfig, RemoteNodeConfigEditScope.DialogManagedKeys);

    private string GetDialogEditWarning()
        => RemoteNodeConfigEditScope.BuildWarningMessage(
            _loadedConfig,
            RemoteNodeConfigEditScope.DialogManagedKeys,
            "This dialog only manages role, port, storage, and cluster basics for a registered node record.");

    private static string BuildUrl(string? host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
            return port > 0 ? $"http://localhost:{port}" : string.Empty;

        return port > 0 ? $"http://{host}:{port}" : $"http://{host}";
    }
}
