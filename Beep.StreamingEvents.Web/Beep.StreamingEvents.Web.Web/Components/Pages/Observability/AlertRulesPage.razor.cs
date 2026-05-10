using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class AlertRulesPage
{
    private const string ActiveStatusValue = "Active";
    private const string MutedStatusValue = "Muted";
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.AlertRules();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private static readonly IReadOnlyList<TableExportColumn<AlertRuleDto>> _alertRuleExportColumns =
        AlertRuleColumnRegistry.Columns;

    private bool _showCreate;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string _searchText = string.Empty;
    private string _severityFilter = string.Empty;
    private string _statusFilter = string.Empty;
    private IReadOnlyList<AlertRuleDto> _alertRules = [];
    private IReadOnlyList<AlertRuleDto> FilteredAlertRules => _alertRules
        .Where(MatchesFilters)
        .OrderBy(rule => rule.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private IReadOnlyList<string> AvailableSeverities => _alertRules
        .Select(rule => rule.Severity)
        .Where(severity => !string.IsNullOrWhiteSpace(severity))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(severity => severity, StringComparer.OrdinalIgnoreCase)
        .ToList();
    private string AlertRulesEmptyStateMessage => _alertRules.Count == 0
        ? "No alert rules configured."
        : "No alert rules match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadAlertRulesAsync().ConfigureAwait(false);
    }

    private void OpenCreate() => _showCreate = true;

    private async Task CloseCreate(bool saved)
    {
        _showCreate = false;
        if (saved)
        {
            Snackbar.Add("Alert rule created.", Severity.Success);
            await LoadAlertRulesAsync().ConfigureAwait(false);
        }
    }

    private async Task ToggleMute(AlertRuleDto rule)
    {
        var result = await AdminClient.ToggleAlertMuteAsync(rule.RuleId).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value is null)
        {
            _error = result.ErrorMessage ?? "Failed to update alert rule";
            return;
        }

        _alertRules = _alertRules
            .Select(current => current.RuleId == result.Value.RuleId ? result.Value : current)
            .ToList();

        Snackbar.Add(result.Value.IsMuted ? $"{rule.Name} muted." : $"{rule.Name} unmuted.", Severity.Info);
    }

    private async Task LoadAlertRulesAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetAlertRulesAsync().ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _alertRules = [];
                _error = result.ErrorMessage ?? "Failed to load alert rules";
                return;
            }

            _alertRules = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private Task ExportAlertRulesCsvAsync()
        => ExportAlertRulesAsync(
            "csv",
            "text/csv;charset=utf-8",
            rules => TableExportHelpers.ToCsv(rules, _alertRuleExportColumns),
            count => $"Exported {count} filtered alert rule(s) as CSV.");

    private Task ExportAlertRulesJsonAsync()
        => ExportAlertRulesAsync(
            "json",
            "application/json;charset=utf-8",
            rules => TableExportHelpers.ToJson(rules, _alertRuleExportColumns),
            count => $"Exported {count} filtered alert rule(s) as JSON.");

    private async Task ExportAlertRulesAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<AlertRuleDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var rules = FilteredAlertRules;
        if (rules.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(rules);
            var fileName = TableExportHelpers.BuildFileName("alert-rules", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(rules.Count), Severity.Success);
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

    private static MudBlazor.Color SeverityColor(string severity) => severity switch
    {
        "Critical" => MudBlazor.Color.Error,
        "Warning"  => MudBlazor.Color.Warning,
        _          => MudBlazor.Color.Info
    };

    private static string StatusLabel(AlertRuleDto rule)
        => rule.IsMuted ? MutedStatusValue : ActiveStatusValue;

    private bool MatchesFilters(AlertRuleDto rule)
    {
        if (!string.IsNullOrWhiteSpace(_severityFilter)
            && !string.Equals(rule.Severity, _severityFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_statusFilter)
            && !string.Equals(StatusLabel(rule), _statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_searchText))
            return true;

        var condition = $"{rule.Metric} {rule.Operator} {rule.Threshold} for {rule.Duration}";

        return Contains(rule.Name, _searchText)
            || Contains(rule.Metric, _searchText)
            || Contains(rule.Operator, _searchText)
            || Contains(rule.Duration, _searchText)
            || Contains(rule.Severity, _searchText)
            || Contains(StatusLabel(rule), _searchText)
            || condition.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
            || rule.Threshold.ToString().Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}
