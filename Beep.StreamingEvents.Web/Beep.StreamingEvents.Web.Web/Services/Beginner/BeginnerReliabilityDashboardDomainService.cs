using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerReliabilityDashboardDomainService
{
    BeginnerReliabilityDashboardViewState BuildViewState(BeginnerReliabilityDashboardSnapshot snapshot, string clusterId, bool loadFailed);
}

public sealed class BeginnerReliabilityDashboardDomainService : IBeginnerReliabilityDashboardDomainService
{
    public BeginnerReliabilityDashboardViewState BuildViewState(BeginnerReliabilityDashboardSnapshot snapshot, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerReliabilityDashboardViewState(
                NextStep: new BeginnerReliabilityNextStep(
                    Label: "Connection issue",
                    Title: "We could not load reliability status",
                    Description: "Refresh this page or walk through the beginner guide before acting on reliability data.",
                    ActionText: "Open guided tour",
                    Route: NavConstants.BeginnerClusterGettingStarted(clusterId),
                    Color: Color.Warning,
                    ActionVariant: Variant.Outlined),
                Alerts:
                [
                    new BeginnerReliabilityAlert(
                        Severity.Error,
                        Icons.Material.Filled.SyncProblem,
                        "The reliability summary is unavailable right now. Verify admin connectivity and retry.",
                        "Open guided tour",
                        NavConstants.BeginnerClusterGettingStarted(clusterId))
                ]);
        }

        return new BeginnerReliabilityDashboardViewState(
                    NextStep: BuildNextStep(snapshot, clusterId),
                    Alerts: BuildAlerts(snapshot, clusterId));
    }

                private static BeginnerReliabilityNextStep BuildNextStep(BeginnerReliabilityDashboardSnapshot snapshot, string clusterId)
    {
        if (snapshot.DlqCount > 0)
        {
            return new BeginnerReliabilityNextStep(
                Label: "Needs attention",
                Title: "Review failed messages first",
                Description: $"{snapshot.DlqCount} failed message(s) are waiting in the Dead Letter Queue. Clear those before you keep expanding the workspace.",
                ActionText: "Open DLQ",
                Route: NavConstants.BeginnerClusterDlq(clusterId),
                Color: Color.Warning,
                ActionVariant: Variant.Filled);
        }

        if (snapshot.OutboxPendingCount > 10)
        {
            return new BeginnerReliabilityNextStep(
                Label: "Watch delivery",
                Title: "Outbox delivery is still catching up",
                Description: $"{snapshot.OutboxPendingCount} outbox message(s) are still pending. Check whether delivery is simply busy or actually blocked.",
                ActionText: "Open outbox",
                Route: NavConstants.BeginnerClusterOutbox(clusterId),
                Color: Color.Info,
                ActionVariant: Variant.Outlined);
        }

        if (snapshot.SagaCount > 0)
        {
            return new BeginnerReliabilityNextStep(
                Label: "In progress",
                Title: "Workflow coordination is active",
                Description: $"{snapshot.SagaCount} saga workflow(s) are active. Review them if you need to understand where long-running processing stands.",
                ActionText: "Open sagas",
                Route: NavConstants.BeginnerClusterSagas(clusterId),
                Color: Color.Info,
                ActionVariant: Variant.Outlined);
        }

        return new BeginnerReliabilityNextStep(
            Label: "Healthy",
            Title: "Nothing is blocked right now",
            Description: "Your beginner workspace does not currently show failed messages or a growing outbox backlog. Keep shipping, or inspect the reliability tools for extra confidence.",
            ActionText: "Open outbox",
                Route: NavConstants.BeginnerClusterOutbox(clusterId),
            Color: Color.Success,
            ActionVariant: Variant.Outlined);
    }

            private static IReadOnlyList<BeginnerReliabilityAlert> BuildAlerts(BeginnerReliabilityDashboardSnapshot snapshot, string clusterId)
    {
        var alerts = new List<BeginnerReliabilityAlert>();

        if (snapshot.DlqCount > 0)
        {
            alerts.Add(new BeginnerReliabilityAlert(
                Severity.Warning,
                Icons.Material.Filled.Warning,
                $"You have {snapshot.DlqCount} failed message(s) in the Dead Letter Queue that need attention.",
                "Review them now",
                NavConstants.BeginnerClusterDlq(clusterId)));
        }

        if (snapshot.OutboxPendingCount > 10)
        {
            alerts.Add(new BeginnerReliabilityAlert(
                Severity.Info,
                Icons.Material.Filled.Info,
                $"{snapshot.OutboxPendingCount} messages are still waiting in the outbox. This can be normal under load, but it is worth checking if the number keeps climbing.",
                "Open outbox",
                NavConstants.BeginnerClusterOutbox(clusterId)));
        }

        if (snapshot.SagaCount > 0 && snapshot.DlqCount == 0)
        {
            alerts.Add(new BeginnerReliabilityAlert(
                Severity.Info,
                Icons.Material.Filled.AccountTree,
                $"{snapshot.SagaCount} saga workflow(s) are active. Review them if a multi-step process seems stalled.",
                "View workflows",
                NavConstants.BeginnerClusterSagas(clusterId)));
        }

        return alerts;
    }
}

public sealed record BeginnerReliabilityDashboardViewState(
    BeginnerReliabilityNextStep NextStep,
    IReadOnlyList<BeginnerReliabilityAlert> Alerts);

public sealed record BeginnerReliabilityNextStep(
    string Label,
    string Title,
    string Description,
    string ActionText,
    string Route,
    Color Color,
    Variant ActionVariant);

public sealed record BeginnerReliabilityAlert(
    Severity Severity,
    string Icon,
    string Message,
    string ActionText,
    string Route);