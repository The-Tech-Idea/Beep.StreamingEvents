using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Tools;

public interface IDiagnosticsWorkflowDomainService
{
    IReadOnlyList<DiagnosticsWorkflowDefinition> GetWorkflows();
    DiagnosticsWorkflowDefinition GetWorkflow(string key);
    IReadOnlyList<DiagnosticCheckResult> BuildResults(string workflowKey);
    DiagnosticsSummary BuildSummary(IReadOnlyList<DiagnosticCheckResult> results);
    string GetRunActionText(string workflowKey);
    string GetStatusIcon(DiagnosticStatus status);
    Color GetStatusColor(DiagnosticStatus status);
    string GetStatusLabel(DiagnosticStatus status);
    string GetSummaryHeadline(DiagnosticsSummary summary);
    string GetSummaryDescription(DiagnosticsSummary summary, string workflowKey);
}

public sealed class DiagnosticsWorkflowDomainService : IDiagnosticsWorkflowDomainService
{
    private static readonly IReadOnlyList<DiagnosticsWorkflowDefinition> Workflows =
    [
        new(
            "full",
            "Full platform review",
            "Run a broad health pass across storage, memory, network, cluster, security, and throughput.",
            "Use this before broad admin changes or when you need an overall health snapshot.",
            Icons.Material.Filled.FactCheck,
            Color.Primary,
            "Run full review",
            ["Storage", "Memory", "Network", "Cluster", "Security", "Performance"]),
        new(
            "readiness",
            "Deployment readiness",
            "Focus on storage, network, and cluster signals that can block rollout or runtime changes.",
            "Use this before connector rollout, node changes, or environment promotion.",
            Icons.Material.Filled.RocketLaunch,
            Color.Success,
            "Run readiness review",
            ["Storage", "Network", "Cluster", "Performance"]),
        new(
            "security",
            "Security review",
            "Check authentication, key validity, and certificate posture before exposing or sharing access.",
            "Use this before granting access, rotating credentials, or opening external integrations.",
            Icons.Material.Filled.Security,
            Color.Warning,
            "Run security review",
            ["Security", "Network"])
    ];

    private static readonly IReadOnlyList<DiagnosticCheckResult> AllResults =
    [
        new("Storage", "Disk space", DiagnosticStatus.Pass, "45% disk used (180 GB free)", null),
        new("Storage", "File permissions", DiagnosticStatus.Pass, "All required directories are accessible.", null),
        new("Storage", "Storage provider health", DiagnosticStatus.Warning, "Primary provider is responding slowly.", "Check storage network connectivity and latency before rollout."),
        new("Memory", "Heap usage", DiagnosticStatus.Pass, "Heap usage is holding at 62%.", null),
        new("Memory", "GC pressure", DiagnosticStatus.Pass, "Garbage collection activity is within the normal range.", null),
        new("Network", "Port availability", DiagnosticStatus.Pass, "All required ports are available.", null),
        new("Network", "DNS resolution", DiagnosticStatus.Pass, "DNS is resolving service endpoints correctly.", null),
        new("Network", "Latency", DiagnosticStatus.Warning, "Average latency is 45 ms against a 30 ms target.", "Review routing and cross-node network placement."),
        new("Cluster", "Node connectivity", DiagnosticStatus.Pass, "All cluster nodes are connected.", null),
        new("Cluster", "Replication status", DiagnosticStatus.Pass, "Replication factor is met for all partitions.", null),
        new("Cluster", "Leader election", DiagnosticStatus.Pass, "Leaders are assigned for all partitions.", null),
        new("Security", "Auth configuration", DiagnosticStatus.Pass, "Authentication is enabled.", null),
        new("Security", "API key validity", DiagnosticStatus.Fail, "Two API keys are expired.", "Rotate expired keys before continuing."),
        new("Security", "Certificate expiry", DiagnosticStatus.Pass, "Certificates remain valid for more than 180 days.", null),
        new("Performance", "Publish latency", DiagnosticStatus.Pass, "Average publish latency is 2 ms.", null),
        new("Performance", "Consume latency", DiagnosticStatus.Pass, "Average consume latency is 3 ms.", null),
        new("Performance", "Throughput", DiagnosticStatus.Warning, "Throughput is already at 70% capacity.", "Monitor for bottlenecks before adding more workload."),
    ];

    public IReadOnlyList<DiagnosticsWorkflowDefinition> GetWorkflows() => Workflows;

    public DiagnosticsWorkflowDefinition GetWorkflow(string key)
        => Workflows.FirstOrDefault(workflow => string.Equals(workflow.Key, key, StringComparison.OrdinalIgnoreCase))
           ?? Workflows[0];

    public IReadOnlyList<DiagnosticCheckResult> BuildResults(string workflowKey)
    {
        var workflow = GetWorkflow(workflowKey);
        return AllResults
            .Where(result => workflow.Categories.Contains(result.Category, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    public DiagnosticsSummary BuildSummary(IReadOnlyList<DiagnosticCheckResult> results)
    {
        var passCount = results.Count(result => result.Status == DiagnosticStatus.Pass);
        var warningCount = results.Count(result => result.Status == DiagnosticStatus.Warning);
        var failCount = results.Count(result => result.Status == DiagnosticStatus.Fail);
        var healthScore = results.Count == 0 ? 0 : (int)Math.Round((double)passCount / results.Count * 100, MidpointRounding.AwayFromZero);
        var overallColor = failCount > 0 ? Color.Error : warningCount > 0 ? Color.Warning : results.Count == 0 ? Color.Default : Color.Success;
        return new DiagnosticsSummary(passCount, warningCount, failCount, healthScore, overallColor);
    }

    public string GetRunActionText(string workflowKey) => GetWorkflow(workflowKey).ActionLabel;

    public string GetStatusIcon(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Pass => Icons.Material.Filled.CheckCircle,
        DiagnosticStatus.Warning => Icons.Material.Filled.Warning,
        DiagnosticStatus.Fail => Icons.Material.Filled.Cancel,
        _ => Icons.Material.Filled.HelpOutline
    };

    public Color GetStatusColor(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Pass => Color.Success,
        DiagnosticStatus.Warning => Color.Warning,
        DiagnosticStatus.Fail => Color.Error,
        _ => Color.Default
    };

    public string GetStatusLabel(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Pass => "Pass",
        DiagnosticStatus.Warning => "Warning",
        DiagnosticStatus.Fail => "Fail",
        _ => "Unknown"
    };

    public string GetSummaryHeadline(DiagnosticsSummary summary) => summary switch
    {
        { FailCount: > 0 } => "Immediate follow-up is required.",
        { WarningCount: > 0 } => "The system is usable, but warnings should be reviewed first.",
        { HealthScore: > 0 } => "The selected workflow is healthy.",
        _ => "No checks have been run yet."
    };

    public string GetSummaryDescription(DiagnosticsSummary summary, string workflowKey)
    {
        var workflow = GetWorkflow(workflowKey);

        if (summary.FailCount > 0)
            return $"{workflow.Title} found {summary.FailCount} blocking issue(s). Resolve failures before making changes tied to this workflow.";

        if (summary.WarningCount > 0)
            return $"{workflow.Title} found {summary.WarningCount} warning(s). Review them before rollout or admin changes.";

        if (summary.HealthScore > 0)
            return $"{workflow.Title} completed without warnings. The environment looks ready for the selected task.";

        return workflow.Guidance;
    }
}

public sealed record DiagnosticsWorkflowDefinition(
    string Key,
    string Title,
    string Description,
    string Guidance,
    string Icon,
    Color Color,
    string ActionLabel,
    IReadOnlyList<string> Categories);

public sealed record DiagnosticCheckResult(
    string Category,
    string Check,
    DiagnosticStatus Status,
    string Message,
    string? Recommendation);

public sealed record DiagnosticsSummary(
    int PassCount,
    int WarningCount,
    int FailCount,
    int HealthScore,
    Color OverallColor);

public enum DiagnosticStatus
{
    Pass,
    Warning,
    Fail
}