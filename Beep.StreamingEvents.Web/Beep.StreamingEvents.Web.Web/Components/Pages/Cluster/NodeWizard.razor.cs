using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public partial class NodeWizard
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NodeWizardConnectivityService ConnectivityService { get; set; } = default!;
    [Inject] private NodeWizardStorageValidationService StorageValidationService { get; set; } = default!;
    [Inject] private NodeWizardSmokeTestService SmokeTestService { get; set; } = default!;

    private readonly NodeWizardDraft _draft = new();
    private IReadOnlyList<NodeSummaryDto> _existingNodes = Array.Empty<NodeSummaryDto>();
    private int _activeStep;
    private bool _isLoadingContext;
    private bool _isBusy;
    private bool _isRunningStorageChecks;
    private bool _isRunningPreflight;
    private bool _isCreationComplete;
    private string? _contextWarning;
    private string? _submitError;
    private string _lastSuggestedNodeId = string.Empty;
    private string _lastSuggestedUrl = string.Empty;
    private string _lastStorageCheckFingerprint = string.Empty;
    private string _lastPreflightFingerprint = string.Empty;
    private NodeWizardStorageCheckResult _storageCheckResult = NodeWizardStorageCheckResult.Empty;
    private NodeWizardPreflightResult _preflightResult = NodeWizardPreflightResult.Empty;
    private IReadOnlyList<NodeWizardWorkflowStep> _workflowSteps = Array.Empty<NodeWizardWorkflowStep>();
    private NodeSummaryDto? _createdNode;
    private NodeWizardProbeCheck? _postCreateHealthCheck;

    private NodeWizardValidationResult ActiveValidation => _activeStep switch
    {
        0 => NodeWizardValidation.ValidateType(_draft, _existingNodes),
        1 => NodeWizardValidation.ValidateStorage(_draft, _existingNodes),
        2 => NodeWizardValidation.ValidateNetwork(_draft, _existingNodes),
        _ => NodeWizardValidation.ValidateAll(_draft, _existingNodes),
    };

    private bool UsesDataDirectory => string.Equals(_draft.StorageProvider, "file", StringComparison.OrdinalIgnoreCase);
    private bool UsesConnectionString => _draft.StorageProvider is "sqlite" or "litedb" or "postgres" or "sqlserver" or "redis";
    private bool CanAdvance => _isCreationComplete || (!_isLoadingContext && !_isBusy && !_isRunningStorageChecks && !_isRunningPreflight && !ActiveValidation.HasErrors);
    private string PrimaryActionText => _isCreationComplete ? "Close" : _activeStep == 3 ? "Create Node" : "Next";
    private string? CurrentClusterId => _existingNodes.Select(static node => node.ClusterId).FirstOrDefault(static id => !string.IsNullOrWhiteSpace(id));
    private int ExistingControllerCount => _existingNodes.Count(static node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase));
    private int ExistingBrokerCount => _existingNodes.Count(static node => string.Equals(node.Role, "Broker", StringComparison.OrdinalIgnoreCase)
        || string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase));
    private int ExistingObserverCount => _existingNodes.Count(static node => string.Equals(node.Role, "Observer", StringComparison.OrdinalIgnoreCase));
    private int ParsedSeedCount => _draft.GetClusterSeeds().Count;
    private string SelectedRoleTitle => _draft.Role switch
    {
        "ControllerBroker" => "ControllerBroker",
        "Observer" => "Observer",
        _ => "Broker",
    };
    private string SelectedRoleDescription => _draft.Role switch
    {
        "ControllerBroker" => "Owns cluster control-plane work while also remaining eligible to host partitions.",
        "Observer" => "Attaches for passive reads, mirrors, or monitoring without acting as a primary write target.",
        _ => "Handles normal data-plane traffic and partition hosting without acting as the cluster controller.",
    };
    private string StorageProviderSummary
    {
        get
        {
            var providers = _existingNodes
                .Select(static node => string.IsNullOrWhiteSpace(node.StorageProvider) ? "unspecified" : node.StorageProvider)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static provider => provider, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return providers.Length == 0
                ? "No registered nodes yet. Choose the provider you want this cluster to start with."
                : $"Current registered nodes use: {string.Join(", ", providers)}.";
        }
    }
    private bool HasStorageChecks => _storageCheckResult.Checks.Count > 0;
    private bool IsStorageCheckStale => HasStorageChecks && !string.Equals(_lastStorageCheckFingerprint, BuildStorageCheckFingerprint(), StringComparison.Ordinal);
    private string? LastStorageCheckLabel => HasStorageChecks && _storageCheckResult.CheckedAt != DateTimeOffset.MinValue
        ? _storageCheckResult.CheckedAt.ToLocalTime().ToString("HH:mm:ss")
        : null;
    private bool HasPreflightChecks => _preflightResult.Checks.Count > 0;
    private bool IsPreflightStale => HasPreflightChecks && !string.Equals(_lastPreflightFingerprint, BuildPreflightFingerprint(), StringComparison.Ordinal);
    private string? LastPreflightLabel => HasPreflightChecks && _preflightResult.CheckedAt != DateTimeOffset.MinValue
        ? _preflightResult.CheckedAt.ToLocalTime().ToString("HH:mm:ss")
        : null;
    private IReadOnlyList<NodeWizardProbeCheck> VisibleStorageChecks => _activeStep is 1 or 3 ? _storageCheckResult.Checks : Array.Empty<NodeWizardProbeCheck>();
    private IReadOnlyList<NodeWizardProbeCheck> VisiblePreflightChecks => _activeStep >= 2 ? _preflightResult.Checks : Array.Empty<NodeWizardProbeCheck>();
    private bool HasWorkflowSteps => _workflowSteps.Count > 0;
    private string? CreatedNodeStatus => _createdNode?.Status;

    protected override async Task OnInitializedAsync()
    {
        await LoadClusterContextAsync().ConfigureAwait(false);
    }

    private async Task LoadClusterContextAsync()
    {
        _isLoadingContext = true;
        _contextWarning = null;

        try
        {
            var result = await AdminClient.GetNodesAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                _existingNodes = result.Value.ToArray();
            }
            else
            {
                _contextWarning = result.ErrorMessage ?? "Cluster context could not be loaded. Only local validation rules are available right now.";
            }
        }
        catch (Exception ex)
        {
            _contextWarning = $"Cluster context could not be loaded. {ex.Message}";
        }
        finally
        {
            _isLoadingContext = false;
        }

        InitializeDraft();
    }

    private void InitializeDraft()
    {
        if (!string.IsNullOrWhiteSpace(CurrentClusterId))
            _draft.ClusterId = CurrentClusterId;

        if (_existingNodes.Count > 0)
        {
            _draft.ClusterSeedsText = string.Join(", ", _existingNodes
                .Select(static node => node.Url)
                .Where(static url => !string.IsNullOrWhiteSpace(url))
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        _draft.Port = SuggestPort();
        _lastSuggestedUrl = NodeConfigPersistence.BuildUrl("localhost", _draft.Port);
        _draft.Url = _lastSuggestedUrl;

        _lastSuggestedNodeId = BuildSuggestedNodeId(_draft.Role);
        _draft.NodeId = _lastSuggestedNodeId;
    }

    private async Task ContinueOrSubmitAsync()
    {
        if (_isCreationComplete)
        {
            MudDialog.Close(DialogResult.Ok(true));
            return;
        }

        _submitError = null;
        if (ActiveValidation.HasErrors)
            return;

        if (_activeStep >= 1)
        {
            await EnsureFreshStorageChecksAsync().ConfigureAwait(false);
            if (_storageCheckResult.HasErrors)
                return;
        }

        if (_activeStep >= 2)
        {
            await EnsureFreshPreflightAsync().ConfigureAwait(false);
            if (_preflightResult.HasErrors)
                return;
        }

        if (_activeStep < 3)
        {
            _activeStep++;
            return;
        }

        await SubmitAsync().ConfigureAwait(false);
    }

    private void Back()
    {
        _submitError = null;
        if (_isCreationComplete)
            return;

        if (_activeStep > 0)
            _activeStep--;
    }

    private void Cancel() => MudDialog.Cancel();

    private async Task RunStorageChecksAsync()
    {
        _submitError = null;
        _isRunningStorageChecks = true;
        try
        {
            _storageCheckResult = await StorageValidationService.RunChecksAsync(_draft, _existingNodes).ConfigureAwait(false);
            _lastStorageCheckFingerprint = BuildStorageCheckFingerprint();
        }
        finally
        {
            _isRunningStorageChecks = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private async Task RunPreflightAsync()
    {
        _submitError = null;
        _isRunningPreflight = true;
        try
        {
            _preflightResult = await ConnectivityService.RunPreflightAsync(_draft, _existingNodes).ConfigureAwait(false);
            _lastPreflightFingerprint = BuildPreflightFingerprint();
        }
        finally
        {
            _isRunningPreflight = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private void HandleRoleChanged()
    {
        var suggestedNodeId = BuildSuggestedNodeId(_draft.Role);
        if (string.IsNullOrWhiteSpace(_draft.NodeId)
            || string.Equals(_draft.NodeId, _lastSuggestedNodeId, StringComparison.OrdinalIgnoreCase))
        {
            _draft.NodeId = suggestedNodeId;
        }

        _lastSuggestedNodeId = suggestedNodeId;
    }

    private void HandlePortChanged()
    {
        var suggestedUrl = NodeConfigPersistence.BuildUrl("localhost", _draft.Port);
        if (string.IsNullOrWhiteSpace(_draft.Url)
            || string.Equals(_draft.Url, _lastSuggestedUrl, StringComparison.OrdinalIgnoreCase))
        {
            _draft.Url = suggestedUrl;
        }

        _lastSuggestedUrl = suggestedUrl;
    }

    private async Task SubmitAsync()
    {
        _submitError = null;
        _isBusy = true;
        _isCreationComplete = false;
        _createdNode = null;
        _postCreateHealthCheck = null;
        _workflowSteps = NodeWizardWorkflowDefinitions.CreateDefault();

        try
        {
            var spec = _draft.ToNodeSpec();
            SetWorkflowStatus("register", NodeWizardWorkflowStatus.Running, "Sending node registration to the admin API...");
            var registerResult = await AdminClient.AdminRegisterNodeAsync(spec).ConfigureAwait(false);
            if (!registerResult.IsSuccess)
            {
                SetWorkflowStatus("register", NodeWizardWorkflowStatus.Failed, registerResult.ErrorMessage ?? "Failed to register node.");
                _submitError = registerResult.ErrorMessage ?? "Failed to register node.";
                return;
            }

            var nodeId = registerResult.Value?.NodeId ?? spec.NodeId;
            SetWorkflowStatus("register", NodeWizardWorkflowStatus.Completed, $"Node '{nodeId}' registration accepted.");

            SetWorkflowStatus("persist", NodeWizardWorkflowStatus.Running, "Persisting the canonical node config...");
            var config = NodeConfigPersistence.BuildConfigForPersistence(nodeId, spec, loadedConfig: null, _draft.FileDataDir, _draft.StorageConnectionString);
            var configResult = await AdminClient.AdminSaveNodeConfigAsync(nodeId, config).ConfigureAwait(false);
            if (!configResult.IsSuccess)
            {
                SetWorkflowStatus("persist", NodeWizardWorkflowStatus.Failed, configResult.ErrorMessage ?? "Failed to persist node configuration.");
                _submitError = configResult.ErrorMessage ?? "Failed to persist node configuration.";
                return;
            }
            SetWorkflowStatus("persist", NodeWizardWorkflowStatus.Completed, "Node configuration persisted.");

            SetWorkflowStatus("visible", NodeWizardWorkflowStatus.Running, "Waiting for the node to appear in the cluster view...");
            var visibilityResult = await ConnectivityService.WaitForNodeAppearanceAsync(
                    nodeId,
                    LoadNodesForProvisioningAsync,
                    timeout: TimeSpan.FromSeconds(30),
                    pollInterval: TimeSpan.FromSeconds(2),
                    CancellationToken.None)
                .ConfigureAwait(false);

            if (visibilityResult.Nodes.Count > 0)
                _existingNodes = visibilityResult.Nodes;

            if (!visibilityResult.IsSuccess)
            {
                SetWorkflowStatus("visible", NodeWizardWorkflowStatus.Failed, visibilityResult.Message);
                _submitError = visibilityResult.Message;
                return;
            }

            _createdNode = visibilityResult.Node;
            SetWorkflowStatus("visible", NodeWizardWorkflowStatus.Completed, visibilityResult.Message);

            SetWorkflowStatus("health", NodeWizardWorkflowStatus.Running, "Verifying the new node health endpoint...");
            _postCreateHealthCheck = await ConnectivityService.ProbeAdvertisedHealthAsync(_draft.Url, CancellationToken.None).ConfigureAwait(false);

            if (_postCreateHealthCheck.Severity == NodeWizardValidationSeverity.Error)
            {
                SetWorkflowStatus("health", NodeWizardWorkflowStatus.Failed, _postCreateHealthCheck.Message);
                _submitError = _postCreateHealthCheck.Message;
                return;
            }

            SetWorkflowStatus(
                "health",
                _postCreateHealthCheck.Severity == NodeWizardValidationSeverity.Warning
                    ? NodeWizardWorkflowStatus.Warning
                    : NodeWizardWorkflowStatus.Completed,
                _postCreateHealthCheck.Message);

            SetWorkflowStatus("smoke", NodeWizardWorkflowStatus.Running, "Publishing and reading a smoke-test message through the cluster...");
            var smokeTestResult = await SmokeTestService.RunAsync(_draft, _existingNodes, CancellationToken.None).ConfigureAwait(false);
            if (!smokeTestResult.IsSuccess)
            {
                SetWorkflowStatus("smoke", NodeWizardWorkflowStatus.Failed, smokeTestResult.Message);
                _submitError = smokeTestResult.Message;
                return;
            }

            SetWorkflowStatus(
                "smoke",
                smokeTestResult.Severity == NodeWizardValidationSeverity.Warning
                    ? NodeWizardWorkflowStatus.Warning
                    : NodeWizardWorkflowStatus.Completed,
                smokeTestResult.Message);

            SetWorkflowStatus("storage", NodeWizardWorkflowStatus.Running, "Re-validating the configured storage path or connection after node creation...");
            _storageCheckResult = await StorageValidationService.RunChecksAsync(_draft, _existingNodes).ConfigureAwait(false);
            _lastStorageCheckFingerprint = BuildStorageCheckFingerprint();

            var storageErrors = _storageCheckResult.Checks
                .Where(static check => check.Severity == NodeWizardValidationSeverity.Error)
                .ToArray();
            if (storageErrors.Length > 0)
            {
                var message = storageErrors[0].Message;
                SetWorkflowStatus("storage", NodeWizardWorkflowStatus.Failed, message);
                _submitError = message;
                return;
            }

            var storageWarnings = _storageCheckResult.Checks
                .Where(static check => check.Severity == NodeWizardValidationSeverity.Warning)
                .ToArray();
            var storageMessage = storageWarnings.Length > 0
                ? storageWarnings[0].Message
                : "Storage configuration remains accessible and writable after creation.";

            SetWorkflowStatus(
                "storage",
                storageWarnings.Length > 0 ? NodeWizardWorkflowStatus.Warning : NodeWizardWorkflowStatus.Completed,
                storageMessage);

            _isCreationComplete = true;
        }
        finally
        {
            _isBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private int SuggestPort()
    {
        var highestPort = _existingNodes
            .Select(static node => node.Port)
            .Where(static port => port > 0)
            .DefaultIfEmpty(9090)
            .Max();

        return highestPort >= 65535 ? 65535 : Math.Max(1024, highestPort + 1);
    }

    private string BuildSuggestedNodeId(string role)
    {
        var prefix = role switch
        {
            "ControllerBroker" => "node-controller",
            "Observer" => "node-observer",
            _ => "node-broker",
        };

        var suffix = 1;
        while (_existingNodes.Any(node => string.Equals(node.NodeId, $"{prefix}-{suffix}", StringComparison.OrdinalIgnoreCase)))
            suffix++;

        return $"{prefix}-{suffix}";
    }

    private async Task EnsureFreshPreflightAsync()
    {
        if (HasPreflightChecks && !IsPreflightStale)
            return;

        await RunPreflightAsync().ConfigureAwait(false);
    }

    private async Task EnsureFreshStorageChecksAsync()
    {
        if (HasStorageChecks && !IsStorageCheckStale)
            return;

        await RunStorageChecksAsync().ConfigureAwait(false);
    }

    private Task<OperationResult<IReadOnlyList<NodeSummaryDto>>> LoadNodesForProvisioningAsync(CancellationToken ct)
        => AdminClient.GetNodesAsync(ct);

    private void SetWorkflowStatus(string key, NodeWizardWorkflowStatus status, string? detail)
    {
        DateTimeOffset? completedAt = status is NodeWizardWorkflowStatus.Completed or NodeWizardWorkflowStatus.Warning or NodeWizardWorkflowStatus.Failed
            ? DateTimeOffset.UtcNow
            : null;

        _workflowSteps = _workflowSteps
            .Select(step => step.Key == key
                ? step with { Status = status, Detail = detail, CompletedAt = completedAt }
                : step)
            .ToArray();
    }

    private string BuildPreflightFingerprint()
        => string.Join(
            "|",
            _draft.NodeId.Trim(),
            _draft.Url.Trim(),
            _draft.Port,
            _draft.LeaderUrl?.Trim() ?? string.Empty,
            _draft.ClusterSeedsText.Trim(),
            _draft.Role.Trim());

    private string BuildStorageCheckFingerprint()
        => string.Join(
            "|",
            _draft.StorageProvider.Trim(),
            _draft.FileDataDir.Trim(),
            _draft.StorageConnectionString.Trim(),
            _existingNodes.Count);

    private static Severity GetSeverity(NodeWizardValidationSeverity severity) => severity switch
    {
        NodeWizardValidationSeverity.Warning => Severity.Warning,
        NodeWizardValidationSeverity.Error => Severity.Error,
        _ => Severity.Info,
    };

    private static Color GetWorkflowColor(NodeWizardWorkflowStatus status)
        => NodeWizardWorkflowDefinitions.GetColor(status);

    private static string DisplayOrDash(string? value)
        => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private string DisplaySeeds()
        => ParsedSeedCount == 0 ? "—" : string.Join(", ", _draft.GetClusterSeeds());
}