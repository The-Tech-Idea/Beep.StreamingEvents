using Beep.StreamingEvents.Web.Web.Services.Tools;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tools;

public partial class DiagnosticsPage : ComponentBase
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ToolsDiagnostics();

    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IDiagnosticsWorkflowDomainService WorkflowService { get; set; } = default!;

    private bool _running;
    private string _selectedWorkflowKey = "full";
    private IReadOnlyList<DiagnosticCheckResult> _results = Array.Empty<DiagnosticCheckResult>();
    private DiagnosticsSummary _summary = new(0, 0, 0, 0, Color.Default);

    private IReadOnlyList<DiagnosticsWorkflowDefinition> Workflows => WorkflowService.GetWorkflows();
    private DiagnosticsWorkflowDefinition SelectedWorkflow => WorkflowService.GetWorkflow(_selectedWorkflowKey);
    private IEnumerable<IGrouping<string, DiagnosticCheckResult>> ResultGroups => _results.GroupBy(result => result.Category);
    private string RunActionText => WorkflowService.GetRunActionText(_selectedWorkflowKey);
    private int ActionItemCount => _summary.WarningCount + _summary.FailCount;
    private string HealthScoreLabel => _results.Count == 0 ? (_running ? "Running" : "Not run") : $"{_summary.HealthScore}%";
    private string SummaryHeadline => WorkflowService.GetSummaryHeadline(_summary);
    private string SummaryDescription => WorkflowService.GetSummaryDescription(_summary, _selectedWorkflowKey);
    private Severity SummarySeverity => _summary.FailCount > 0 ? Severity.Error : _summary.WarningCount > 0 ? Severity.Warning : Severity.Success;

    private void SelectWorkflow(string workflowKey)
    {
        _selectedWorkflowKey = workflowKey;
        _results = Array.Empty<DiagnosticCheckResult>();
        _summary = new DiagnosticsSummary(0, 0, 0, 0, Color.Default);
    }

    private async Task RunDiagnostics()
    {
        _running = true;
        await Task.Delay(2000).ConfigureAwait(false);

        _results = WorkflowService.BuildResults(_selectedWorkflowKey);
        _summary = WorkflowService.BuildSummary(_results);
        _running = false;

        Snackbar.Add($"{SelectedWorkflow.Title} complete.", Severity.Info);
    }
}
