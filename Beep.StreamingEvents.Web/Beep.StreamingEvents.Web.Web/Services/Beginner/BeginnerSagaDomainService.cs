using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerSagaDomainService
{
    BeginnerSagaViewState BuildViewState(IReadOnlyList<SagaInstanceDto> sagas, string clusterId, bool loadFailed);
    Color GetStatusColor(string? status);
    string GetCurrentStepLabel(string? currentStep);
}

public sealed class BeginnerSagaDomainService : IBeginnerSagaDomainService
{
    public BeginnerSagaViewState BuildViewState(IReadOnlyList<SagaInstanceDto> sagas, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerSagaViewState(
                Summary: new BeginnerSagaSummary(
                    Kicker: "Connection issue",
                    Title: "We could not load saga workflow status",
                    Description: "Retry after checking admin connectivity, or return to the beginner reliability overview for a broader status check.",
                    Color: Color.Warning,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    UseAdvancedMode: false,
                    RunningCount: 0,
                    FailedCount: 0,
                    DistinctSagaTypeCount: 0),
                EmptyState: new BeginnerSagaEmptyState(
                    Title: "Workflow status is unavailable",
                    Description: "The saga workflow view could not be loaded right now."));
        }

        if (sagas.Count == 0)
        {
            return new BeginnerSagaViewState(
                Summary: new BeginnerSagaSummary(
                    Kicker: "Idle",
                    Title: "No active workflows are running",
                    Description: "Sagas help manage complex multi-step work. This view becomes useful when a distributed process is still in progress or looks stuck.",
                    Color: Color.Info,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    UseAdvancedMode: false,
                    RunningCount: 0,
                    FailedCount: 0,
                    DistinctSagaTypeCount: 0),
                EmptyState: new BeginnerSagaEmptyState(
                    Title: "No active workflows",
                    Description: "Sagas help you manage complex multi-step processes."));
        }

        var runningCount = sagas.Count(saga => string.Equals(saga.Status, "running", StringComparison.OrdinalIgnoreCase));
        var failedCount = sagas.Count(saga => string.Equals(saga.Status, "failed", StringComparison.OrdinalIgnoreCase));
        var distinctSagaTypeCount = sagas
            .Select(saga => saga.SagaType)
            .Where(sagaType => !string.IsNullOrWhiteSpace(sagaType))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var description = failedCount > 0
            ? $"{failedCount} workflow(s) show a failed state. Open the advanced tracker to inspect which step stalled and whether compensation is needed."
            : $"{runningCount} workflow(s) are currently coordinating distributed work across {distinctSagaTypeCount} workflow type(s). Open the advanced tracker if you need step-by-step detail.";

        return new BeginnerSagaViewState(
            Summary: new BeginnerSagaSummary(
                Kicker: failedCount > 0 ? "Needs review" : "In progress",
                Title: failedCount > 0 ? "Some workflow coordination has failed" : "Workflow coordination is active",
                Description: description,
                Color: failedCount > 0 ? Color.Warning : Color.Info,
                ActionText: "Open advanced tracker",
                ActionRoute: NavConstants.Sagas,
                UseAdvancedMode: true,
                RunningCount: runningCount,
                FailedCount: failedCount,
                DistinctSagaTypeCount: distinctSagaTypeCount),
            EmptyState: new BeginnerSagaEmptyState(
                Title: "No active workflows",
                Description: "Sagas help you manage complex multi-step processes."));
    }

    public Color GetStatusColor(string? status) => status?.ToLowerInvariant() switch
    {
        "running" => Color.Info,
        "completed" => Color.Success,
        "failed" => Color.Error,
        "compensating" => Color.Warning,
        _ => Color.Default
    };

    public string GetCurrentStepLabel(string? currentStep)
        => string.IsNullOrWhiteSpace(currentStep) ? "Starting" : currentStep;
}

public sealed record BeginnerSagaViewState(BeginnerSagaSummary Summary, BeginnerSagaEmptyState EmptyState);

public sealed record BeginnerSagaSummary(
    string Kicker,
    string Title,
    string Description,
    Color Color,
    string ActionText,
    string ActionRoute,
    bool UseAdvancedMode,
    int RunningCount,
    int FailedCount,
    int DistinctSagaTypeCount);

public sealed record BeginnerSagaEmptyState(string Title, string Description);