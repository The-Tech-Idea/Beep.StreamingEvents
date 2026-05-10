using System;
using System.Collections.Generic;
using System.Linq;
using Beep.StreamingEvents.Web.Contracts.Runtime;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public partial class LocalRuntime
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private NodeRuntimeProfileHttpClient RuntimeClient { get; set; } = default!;

    private static readonly IReadOnlyList<NodeRuntimeStarterProfileTemplate> _starterProfiles = NodeRuntimeStarterProfiles.List();
    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.LocalRuntime();

    private bool _isLoading;
    private bool _isSaving;
    private string _configPath = BeepStreamConfigFile.GetUserNodeConfigPath();
    private string? _effectiveConfigPath;
    private string _nodeId = string.Empty;
    private string _displayName = string.Empty;
    private string _role = "Broker";
    private string _storageProvider = "memory";
    private string _storageValue = string.Empty;
    private string _loadedStorageProvider = "memory";
    private string? _loadedStorageValue;
    private bool _migrateActiveDataBeforeRestart;
    private bool _clusterEnabled;
    private string _clusterSeedsText = string.Empty;
    private int _replicationFactor = 1;
    private bool _httpEnabled;
    private int _httpPort = 9091;
    private bool _healthEnabled = true;
    private string? _statusSummary;
    private string? _statusDetail;
    private Severity _statusSeverity = Severity.Info;
    private IReadOnlyList<string> _warnings = Array.Empty<string>();
    private IReadOnlyList<OperatorValidationIssue> _validationIssues = Array.Empty<OperatorValidationIssue>();
    private IReadOnlyList<string> _effectiveSources = Array.Empty<string>();
    private IReadOnlyList<NodeRuntimeStarterSettingExplanation> _starterProfileExplanations = Array.Empty<NodeRuntimeStarterSettingExplanation>();
    private bool _requiresRestart;
    private string? _selectedStarterProfileId = _starterProfiles.FirstOrDefault(profile => profile.Recommended)?.Id;
    private string? _previewJson;

    private string DefaultConfigPath => BeepStreamConfigFile.GetUserNodeConfigPath();
    private bool UsesDataDirectory => SelectedStorageProvider == "file";
    private bool UsesConnectionString => SelectedStorageProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";
    private string SelectedStorageProvider => string.IsNullOrWhiteSpace(_storageProvider)
        ? "memory"
        : _storageProvider.Trim().ToLowerInvariant();
    private NodeRuntimeStarterProfileTemplate? SelectedStarterProfile => NodeRuntimeStarterProfiles.GetById(_selectedStarterProfileId);
    private bool CanExportActiveDataBeforeRestart => !string.Equals(SelectedStorageProvider, "memory", StringComparison.OrdinalIgnoreCase)
        && (!string.Equals(_loadedStorageProvider, SelectedStorageProvider, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(_loadedStorageValue, GetStorageValueForSave(), StringComparison.Ordinal));
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? Beep.StreamingEvents.Web.Web.Constants.NavConstants.Cluster : Beep.StreamingEvents.Web.Web.Constants.NavConstants.ClusterDetail(ClusterId);

    protected override Task OnParametersSetAsync()
    {
        _breadcrumbs = BreadcrumbFactory.LocalRuntime(ClusterId);
        return ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        _isLoading = true;
        ResetOperationState();

        try
        {
            var response = await RuntimeClient.GetProfileAsync(GetOptionalConfigPath()).ConfigureAwait(false);
            ApplyResponse(response, Severity.Info);

            if (response.IsSuccess && response.Profile is not null)
                ApplyProfile(response.Profile);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task SaveAsync()
    {
        _isSaving = true;
        ResetOperationState();

        try
        {
            IReadOnlyList<string> additionalWarnings = Array.Empty<string>();
            if (_migrateActiveDataBeforeRestart && CanExportActiveDataBeforeRestart)
            {
                var previewResponse = await RuntimeClient.SaveProfileAsync(BuildSaveRequest(dryRun: true)).ConfigureAwait(false);
                if (!previewResponse.IsSuccess)
                {
                    ApplyResponse(previewResponse, Severity.Error);
                    return;
                }

                additionalWarnings = CombineWarnings(additionalWarnings, previewResponse.Warnings);

                var migrationResponse = await RuntimeClient.SwitchStorageProviderAsync(new NodeRuntimeProfileStorageSwitchRequest(
                    SelectedStorageProvider,
                    GetStorageValueForSave(),
                    Hot: true,
                    ConfigPath: GetResolvedConfigPath())).ConfigureAwait(false);

                if (!migrationResponse.IsSuccess)
                {
                    ApplyResponse(migrationResponse, Severity.Error, additionalWarnings);
                    return;
                }

                additionalWarnings = CombineWarnings(additionalWarnings, migrationResponse.Warnings);
            }

            var response = await RuntimeClient.SaveProfileAsync(BuildSaveRequest()).ConfigureAwait(false);
            ApplyResponse(response, Severity.Success, additionalWarnings);

            if (response.IsSuccess && response.Profile is not null)
                ApplyProfile(response.Profile);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task PreviewAsync()
    {
        _isSaving = true;
        ResetOperationState();

        try
        {
            var response = await RuntimeClient.SaveProfileAsync(BuildSaveRequest(dryRun: true)).ConfigureAwait(false);
            ApplyResponse(response, Severity.Info);
            _previewJson = response.Profile?.PreviewJson;
        }
        finally
        {
            _isSaving = false;
        }
    }

    private void ApplyStarterProfile()
    {
        var selectedStarterProfile = SelectedStarterProfile;
        if (selectedStarterProfile is null)
            return;

        var draft = NodeRuntimeStarterProfiles.CreateDefinition(
            selectedStarterProfile.Id,
            nodeId: string.IsNullOrWhiteSpace(_nodeId) ? null : _nodeId,
            displayName: string.IsNullOrWhiteSpace(_displayName) ? null : _displayName);

        _nodeId = draft.NodeId;
        _displayName = draft.DisplayName ?? string.Empty;
        _role = draft.Role;
        _storageProvider = draft.StorageProvider;
        _storageValue = draft.StorageConnectionOrDataDir ?? string.Empty;
        _clusterEnabled = draft.ClusterEnabled;
        _clusterSeedsText = draft.ClusterSeeds is { Count: > 0 } seeds ? string.Join(", ", seeds) : string.Empty;
        _replicationFactor = Math.Max(1, draft.ReplicationFactor);
        _httpEnabled = draft.HttpEnabled;
        _httpPort = draft.HttpPort;
        _healthEnabled = draft.HealthEnabled;
        _starterProfileExplanations = selectedStarterProfile.Explanations;
        _previewJson = null;
        _statusSummary = $"Applied starter profile '{selectedStarterProfile.Name}'.";
        _statusDetail = selectedStarterProfile.Summary;
        _statusSeverity = Severity.Info;
        _warnings = Array.Empty<string>();
        _validationIssues = Array.Empty<OperatorValidationIssue>();
        _requiresRestart = false;
        _migrateActiveDataBeforeRestart = false;
    }

    private NodeRuntimeProfileApplyRequest BuildSaveRequest(bool dryRun = false)
        => new(
            string.IsNullOrWhiteSpace(_nodeId) ? string.Empty : _nodeId.Trim(),
            string.IsNullOrWhiteSpace(_displayName) ? null : _displayName.Trim(),
            string.IsNullOrWhiteSpace(_role) ? "Broker" : _role.Trim(),
            SelectedStorageProvider,
            GetStorageValueForSave(),
            _clusterEnabled,
            ParseSeeds(_clusterSeedsText),
            Math.Max(1, _replicationFactor),
            _httpEnabled,
            _httpEnabled ? _httpPort : 0,
            _httpEnabled && _healthEnabled,
            GetResolvedConfigPath(),
            dryRun);

    private void ApplyResponse(
        NodeRuntimeProfileActionResponse response,
        Severity successSeverity,
        IReadOnlyList<string>? additionalWarnings = null)
    {
        _statusSummary = response.Summary;
        _statusDetail = response.Detail;
        _statusSeverity = response.IsSuccess ? successSeverity : Severity.Error;
        _warnings = CombineWarnings(response.Warnings, additionalWarnings);
        _validationIssues = response.ValidationIssues ?? Array.Empty<OperatorValidationIssue>();
        _requiresRestart = response.Profile?.RequiresRestart ?? false;
    }

    private void ApplyProfile(NodeRuntimeProfileSnapshot profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.ConfigPath))
        {
            _configPath = profile.ConfigPath;
            _effectiveConfigPath = profile.ConfigPath;
        }
        else
        {
            _effectiveConfigPath = null;
        }

        _nodeId = profile.NodeId;
        _displayName = profile.DisplayName ?? string.Empty;
        _role = string.IsNullOrWhiteSpace(profile.Role) ? "Broker" : profile.Role.Trim();
        _storageProvider = string.IsNullOrWhiteSpace(profile.StorageProvider) ? "memory" : profile.StorageProvider.Trim().ToLowerInvariant();
        _storageValue = NormalizeStorageValue(_storageProvider, profile.StorageConnectionOrDataDir) ?? string.Empty;
        _loadedStorageProvider = _storageProvider;
        _loadedStorageValue = NormalizeStorageValue(_storageProvider, profile.StorageConnectionOrDataDir);
        _clusterEnabled = profile.ClusterEnabled;
        _clusterSeedsText = profile.ClusterSeeds.Count == 0 ? string.Empty : string.Join(", ", profile.ClusterSeeds);
        _replicationFactor = Math.Max(1, profile.ReplicationFactor);
        _httpEnabled = profile.HttpEnabled;
        _httpPort = profile.HttpPort ?? 9091;
        _healthEnabled = profile.HealthEnabled;
        _effectiveSources = profile.EffectiveSources ?? Array.Empty<string>();
        _requiresRestart = profile.RequiresRestart;
    }

    private void ResetOperationState()
    {
        _statusSummary = null;
        _statusDetail = null;
        _statusSeverity = Severity.Info;
        _warnings = Array.Empty<string>();
        _validationIssues = Array.Empty<OperatorValidationIssue>();
        _requiresRestart = false;
        _previewJson = null;
    }

    private string? GetOptionalConfigPath()
        => string.IsNullOrWhiteSpace(_configPath) ? null : _configPath.Trim();

    private string GetResolvedConfigPath()
        => GetOptionalConfigPath() ?? DefaultConfigPath;

    private string? GetStorageValueForSave()
    {
        return NormalizeStorageValue(SelectedStorageProvider, _storageValue);
    }

    private static IReadOnlyList<string> ParseSeeds(string rawSeeds)
        => string.IsNullOrWhiteSpace(rawSeeds)
            ? Array.Empty<string>()
            : rawSeeds
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(seed => !string.IsNullOrWhiteSpace(seed))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

    private static IReadOnlyList<string> CombineWarnings(params IReadOnlyList<string>?[] warningSets)
        => warningSets
            .Where(set => set is { Count: > 0 })
            .SelectMany(set => set!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static string? NormalizeStorageValue(string provider, string? value)
    {
        var normalizedProvider = string.IsNullOrWhiteSpace(provider)
            ? "memory"
            : provider.Trim().ToLowerInvariant();

        if (normalizedProvider == "file")
            return string.IsNullOrWhiteSpace(value) ? "./beep-data" : value.Trim();

        if (normalizedProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis")
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        return null;
    }
}