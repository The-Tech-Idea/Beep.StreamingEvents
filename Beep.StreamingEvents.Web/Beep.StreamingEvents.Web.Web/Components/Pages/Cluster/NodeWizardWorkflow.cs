using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal enum NodeWizardWorkflowStatus
{
    Pending,
    Running,
    Completed,
    Warning,
    Failed,
}

internal sealed record NodeWizardWorkflowStep(
    string Key,
    string Title,
    NodeWizardWorkflowStatus Status,
    string? Detail = null,
    DateTimeOffset? CompletedAt = null);

internal sealed record NodeWizardNodeAppearanceResult(
    NodeSummaryDto? Node,
    IReadOnlyList<NodeSummaryDto> Nodes,
    int Attempts,
    NodeWizardValidationSeverity Severity,
    string Message)
{
    public bool IsSuccess => Node is not null && Severity != NodeWizardValidationSeverity.Error;
}

internal static class NodeWizardWorkflowDefinitions
{
    public static IReadOnlyList<NodeWizardWorkflowStep> CreateDefault()
        =>
        [
            new("register", "Register node", NodeWizardWorkflowStatus.Pending),
            new("persist", "Persist config", NodeWizardWorkflowStatus.Pending),
            new("visible", "Wait for cluster visibility", NodeWizardWorkflowStatus.Pending),
            new("health", "Verify health endpoint", NodeWizardWorkflowStatus.Pending),
            new("smoke", "Publish and read smoke test", NodeWizardWorkflowStatus.Pending),
            new("storage", "Verify storage access", NodeWizardWorkflowStatus.Pending),
        ];

    public static Color GetColor(NodeWizardWorkflowStatus status) => status switch
    {
        NodeWizardWorkflowStatus.Completed => Color.Success,
        NodeWizardWorkflowStatus.Warning => Color.Warning,
        NodeWizardWorkflowStatus.Failed => Color.Error,
        NodeWizardWorkflowStatus.Running => Color.Info,
        _ => Color.Default,
    };
}