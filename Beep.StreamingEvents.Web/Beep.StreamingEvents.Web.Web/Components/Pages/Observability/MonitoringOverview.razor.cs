using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class MonitoringOverview : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Monitoring();

    private bool _isLoading;
    private string? _error;
    private int _nodeCount;
    private int _healthyNodeCount;
    private int _alertRuleCount;
    private int _mutedAlertRuleCount;
    private int _capabilityCount;
    private int _enabledCapabilityCount;

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var nodesTask = AdminClient.GetNodesAsync();
            var alertRulesTask = AdminClient.GetAlertRulesAsync();
            var capabilitiesTask = AdminClient.GetCapabilitiesAsync();

            await Task.WhenAll(nodesTask, alertRulesTask, capabilitiesTask).ConfigureAwait(false);

            var nodesResult = await nodesTask.ConfigureAwait(false);
            if (!nodesResult.IsSuccess || nodesResult.Value is null)
            {
                _nodeCount = 0;
                _healthyNodeCount = 0;
                _error ??= nodesResult.ErrorMessage ?? "Failed to load node monitoring summary";
            }
            else
            {
                _nodeCount = nodesResult.Value.Count;
                _healthyNodeCount = nodesResult.Value.Count(node => string.Equals(node.Status, "Running", StringComparison.OrdinalIgnoreCase));
            }

            var alertRulesResult = await alertRulesTask.ConfigureAwait(false);
            if (!alertRulesResult.IsSuccess || alertRulesResult.Value is null)
            {
                _alertRuleCount = 0;
                _mutedAlertRuleCount = 0;
                _error ??= alertRulesResult.ErrorMessage ?? "Failed to load alert monitoring summary";
            }
            else
            {
                _alertRuleCount = alertRulesResult.Value.Count;
                _mutedAlertRuleCount = alertRulesResult.Value.Count(rule => rule.IsMuted);
            }

            var capabilitiesResult = await capabilitiesTask.ConfigureAwait(false);
            if (!capabilitiesResult.IsSuccess || capabilitiesResult.Value is null)
            {
                _capabilityCount = 0;
                _enabledCapabilityCount = 0;
                _error ??= capabilitiesResult.ErrorMessage ?? "Failed to load capability monitoring summary";
            }
            else
            {
                _capabilityCount = capabilitiesResult.Value.Count;
                _enabledCapabilityCount = capabilitiesResult.Value.Count(capability => capability.IsEnabled);
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _nodeCount = 0;
            _healthyNodeCount = 0;
            _alertRuleCount = 0;
            _mutedAlertRuleCount = 0;
            _capabilityCount = 0;
            _enabledCapabilityCount = 0;
        }
        finally
        {
            _isLoading = false;
        }
    }
}