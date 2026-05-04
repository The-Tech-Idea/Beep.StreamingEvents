using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Alerts;
using Beep.StreamingEvents.Web.Web.Services.Dashboard;
using Beep.StreamingEvents.Web.Web.Services.Metrics;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Store.Cluster;
using Beep.StreamingEvents.Web.Web.Store.Metrics;
using Beep.StreamingEvents.Web.Web.Store.Connectivity;
using Beep.StreamingEvents.Web.Web.Store.SignalRConnection;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public sealed partial class Overview : FluxorComponent, IAsyncDisposable
{
    private const string DashboardExportElementId = "beep-dashboard-export";
    private const string DashboardExportFileName  = "beep-dashboard-overview";

    [Inject] private IStreamingAdminClient         AdminClient        { get; set; } = default!;
    [Inject] private IState<ClusterState>          ClusterState       { get; set; } = default!;
    [Inject] private IState<MetricsState>          MetricsState       { get; set; } = default!;
    [Inject] private IState<SignalRConnectionState> SignalRState       { get; set; } = default!;
    [Inject] private IState<ConnectivityState>     ConnectivityState  { get; set; } = default!;
    [Inject] private IDispatcher                   Dispatcher         { get; set; } = default!;
    [Inject] private IJSRuntime                    JS                 { get; set; } = default!;
    [Inject] private ISnackbar                     Snackbar           { get; set; } = default!;
    [Inject] private IPollingPageService           Polling            { get; set; } = default!;
    [Inject] private IDashboardPreferenceService   DashPrefs          { get; set; } = default!;
    [Inject] private IMetricsHistoryService        HistoryService     { get; set; } = default!;
    [Inject] private IAlertRulesDomainService      AlertService       { get; set; } = default!;

    private bool _disposed;
    private string _selectedTimeRangeKey = OverviewPageHelpers.Range5Minutes;
    private bool _exportingImage;
    private bool _exportingPdf;

    private static readonly IReadOnlyList<OverviewWorkspaceSection> WorkspaceSections =
    [
        new("Streams", "Manage topics, messages, consumer groups, and schemas.", "Topics · Messages · Consumer Groups", Icons.Material.Filled.Stream, Color.Primary, NavConstants.Topics, "Open streams", "Core flow"),
        new("Reliability", "Investigate failed messages and long-running delivery workflows.", "Dead Letter Queue · Sagas · Outbox", Icons.Material.Filled.HealthAndSafety, Color.Warning, NavConstants.Dlq, "Open reliability", "Operations"),
        new("Monitoring", "Track throughput, observability, and alert rules.", "Metrics · Observability · Alert Rules", Icons.Material.Filled.MonitorHeart, Color.Info, NavConstants.Metrics, "Open monitoring", "Visibility"),
        new("Platform", "Configure integrations, functions, query tooling, and replication.", "Connectors · Functions · BeepQL", Icons.Material.Filled.Hub, Color.Success, NavConstants.Connectors, "Open platform", "Build"),
        new("Cluster", "Work with nodes, config, local runtime, and platform services.", "Cluster Config · Nodes · Services", Icons.Material.Filled.Dns, Color.Secondary, NavConstants.ClusterConfig, "Open cluster", "Runtime"),
        new("Admin", "Handle tenancy, storage, security, encryption, and quotas.", "Tenants · Storage · Security", Icons.Material.Filled.AdminPanelSettings, Color.Error, NavConstants.Tenants, "Open admin", "Governance"),
        new("Tools", "Run migrations, diagnostics, and import or export utilities.", "Migration · Diagnostics · Import / Export", Icons.Material.Filled.Build, Color.Tertiary, NavConstants.ToolsMigration, "Open tools", "Utility")
    ];

    // Computed from domain services / Fluxor state
    private HubConnectionState _signalRState = HubConnectionState.Disconnected;
    private bool ShowOverviewSkeletons => ClusterState.Value.IsLoading && ClusterState.Value.Summary is null;
    private bool IsRefreshDisabled     => ClusterState.Value.IsLoading || MetricsState.Value.IsLoading || HistoryService.IsLoading;
    private bool HasHistoricalThroughput
        => (HistoryService.MessagesIn?.Points.Count ?? 0) > 0
        || (HistoryService.MessagesOut?.Points.Count ?? 0) > 0;

    private OverviewTimeRangeOption _selectedTimeRange => OverviewPageHelpers.GetTimeRangeOption(_selectedTimeRangeKey);
    private int    HealthyNodeCount    => ClusterState.Value.Summary?.Nodes.Count(n => n.Status is "Running" or "RUNNING") ?? 0;
    private int    OfflineNodeCount    => ClusterState.Value.Summary?.Nodes.Count(n => n.Status is not ("Running" or "RUNNING")) ?? 0;
    private int    UnderReplicatedCount => ClusterState.Value.Summary?.UnderReplicatedPartitions ?? 0;
    private int    OfflinePartitionCount => ClusterState.Value.Summary?.OfflinePartitions ?? 0;

    private Color _freshnessColor => Polling.SecondsSinceRefresh switch
    {
        <= 5  => Color.Success,
        <= 30 => Color.Warning,
        _     => Color.Error
    };

    private Color _signalRColor => _signalRState switch
    {
        HubConnectionState.Connected    => Color.Success,
        HubConnectionState.Reconnecting => Color.Warning,
        _                               => Color.Error
    };

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _signalRState = SignalRState.Value.ConnectionState;

        Polling.Start(
            pollingEnabledCheck: () => ConnectivityState.Value.PollingEnabled,
            onDataTick: () => { RefreshDataCore(); return Task.CompletedTask; },
            onUiTick: async () =>
            {
                _signalRState = SignalRState.Value.ConnectionState;
                await InvokeAsync(StateHasChanged);
            });

        SubscribeToAction<SetPollingEnabledAction>(a =>
        {
            if (!a.Enabled) return;
            RefreshDataCore();
            _ = InvokeAsync(async () =>
            {
                await HistoryService.RefreshAsync(_selectedTimeRangeKey);
                await AlertService.LoadAsync();
                await InvokeAsync(StateHasChanged);
            });
        });
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        await DashPrefs.LoadAsync();   // localStorage only — always fine
        await InvokeAsync(StateHasChanged);

        if (ConnectivityState.Value.PollingEnabled)
        {
            await AlertService.LoadAsync();
            await HistoryService.RefreshAsync(_selectedTimeRangeKey);
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task RefreshNowAsync()
    {
        RefreshDataCore();
        await HistoryService.RefreshAsync(_selectedTimeRangeKey);
        await InvokeAsync(StateHasChanged);
    }

    private async Task HandleTimeRangeChangedAsync(string rangeKey)
    {
        _selectedTimeRangeKey = rangeKey;
        await HistoryService.RefreshAsync(_selectedTimeRangeKey);
        await InvokeAsync(StateHasChanged);
    }

    private void RefreshDataCore()
    {
        Polling.MarkRefreshed();
        Dispatcher.Dispatch(new LoadClusterAction());
        Dispatcher.Dispatch(new LoadCurrentMetricsAction());
        Dispatcher.Dispatch(new LoadMetricSeriesAction(
            [UiConstants.MetricKeyMessagesIn, UiConstants.MetricKeyMessagesOut]));
    }

    // ── Alert operations (delegate to AlertService) ──────────────────

    private async Task CreateAlertThresholdAsync(string presetKey)
    {
        var preset = AlertService.Presets.FirstOrDefault(p =>
            string.Equals(p.Key, presetKey, StringComparison.OrdinalIgnoreCase));
        if (preset is null) return;

        if (AlertService.FindRule(preset) is not null)
        {
            Snackbar.Add($"{preset.Title} already has a configured rule.", Severity.Info);
            return;
        }

        await AlertService.CreateThresholdAsync(presetKey);

        if (AlertService.Error is null)
            Snackbar.Add($"{preset.Title} threshold added.", Severity.Success);

        await InvokeAsync(StateHasChanged);
    }

    private async Task ToggleAlertMuteAsync(string ruleId)
    {
        await AlertService.ToggleMuteAsync(ruleId);

        if (AlertService.Error is null)
        {
            var rule = AlertService.Rules.FirstOrDefault(r =>
                string.Equals(r.RuleId, ruleId, StringComparison.Ordinal));
            if (rule is not null)
                Snackbar.Add(rule.IsMuted ? "Alert rule muted." : "Alert rule unmuted.", Severity.Success);
        }

        await InvokeAsync(StateHasChanged);
    }

    // ── Export operations ─────────────────────────────────────────────

    private async Task ExportDashboardImageAsync()
    {
        _exportingImage = true;
        try
        {
            await JS.InvokeVoidAsync("dashboardOverview.exportAsImage", DashboardExportElementId, DashboardExportFileName);
            Snackbar.Add("Dashboard image exported as SVG.", Severity.Success);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _exportingImage = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task ExportDashboardPdfAsync()
    {
        _exportingPdf = true;
        try
        {
            await JS.InvokeVoidAsync("dashboardOverview.exportAsPdf", DashboardExportElementId, "Beep Cluster Overview");
            Snackbar.Add("Print dialog opened for PDF export.", Severity.Success);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _exportingPdf = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    // ── Metric helpers ────────────────────────────────────────────────

    private MetricSeriesDto? GetSeries(string key) =>
        MetricsState.Value.Series.TryGetValue(key, out var s) ? s : null;

    private int? GetTrend(string key)
    {
        var series = GetSeries(key);
        if (series?.Points is not { Count: >= 2 } pts) return null;
        var last = pts[^1].Value;
        var prev = pts[^2].Value;
        return last > prev * 1.05 ? 1 : last < prev * 0.95 ? -1 : 0;
    }

    // ── Widget helpers (delegate to DashPrefs) ────────────────────────

    private OverviewWidgetDefinition GetWidgetDefinition(string widgetId)
        => OverviewPageHelpers.GetWidgetDefinition(widgetId);

    private string GetWidgetSectionClass(string widgetId)
        => string.Equals(DashPrefs.DropTargetWidgetId, widgetId, StringComparison.Ordinal)
            ? "beep-dashboard-widget beep-dashboard-widget--drop-target"
            : "beep-dashboard-widget";

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await Polling.StopAsync();
        await HistoryService.DisposeAsync();
        await base.DisposeAsync();
    }
}

internal sealed record OverviewWorkspaceSection(
    string Title,
    string Description,
    string Examples,
    string Icon,
    Color Color,
    string Route,
    string ActionText,
    string Badge);
