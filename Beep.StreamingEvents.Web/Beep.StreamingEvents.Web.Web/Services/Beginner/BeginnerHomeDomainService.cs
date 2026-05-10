using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerHomeDomainService
{
    BeginnerHomeViewState BuildViewState(BeginnerHomeSnapshot snapshot, bool loadFailed);
}

public sealed class BeginnerHomeDomainService : IBeginnerHomeDomainService
{
    public BeginnerHomeViewState BuildViewState(BeginnerHomeSnapshot snapshot, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerHomeViewState(
                RecommendedStep: new BeginnerHomeRecommendation(
                    Label: "Refresh first",
                    Title: "Check the workspace connection",
                    Description: "We could not load the current beginner workspace summary. Refresh the page or verify admin connectivity before relying on the next-step guidance.",
                    ActionText: "Open guided tour",
                    Route: NavConstants.BeginnerGettingStarted,
                    Color: Color.Warning),
                WorkspaceStatus: new BeginnerWorkspaceStatus("Unknown", Color.Warning),
                HealthCallout: new BeginnerHealthCallout(
                    Kicker: "Connection issue",
                    Title: "Workspace summary could not be loaded",
                    Description: "Try again after checking platform connectivity or review the guided tour to verify the expected setup flow.",
                    ActionText: "Open guided tour",
                    Route: NavConstants.BeginnerGettingStarted,
                    ActionColor: Color.Warning,
                    ActionVariant: Variant.Outlined));
        }

        var recommended = BuildRecommendation(snapshot);
        var workspaceStatus = snapshot.DlqCount == 0
            ? new BeginnerWorkspaceStatus("All Good", Color.Success)
            : new BeginnerWorkspaceStatus("Needs Attention", Color.Warning);

        var healthCallout = snapshot.DlqCount > 0
            ? new BeginnerHealthCallout(
                Kicker: "Needs attention",
                Title: "Failed messages need review",
                Description: $"{snapshot.DlqCount} message(s) are waiting in the Dead Letter Queue. Review them before moving on.",
                ActionText: "Open DLQ",
                Route: NavConstants.BeginnerDlq,
                ActionColor: Color.Warning,
                ActionVariant: Variant.Filled)
            : new BeginnerHealthCallout(
                Kicker: "Healthy",
                Title: "Nothing is blocked right now",
                Description: "Your simple workspace has no failed messages. Keep building, or check reliability details for extra confidence.",
                ActionText: "Open reliability view",
                Route: NavConstants.BeginnerReliability,
                ActionColor: Color.Success,
                ActionVariant: Variant.Outlined);

        return new BeginnerHomeViewState(recommended, workspaceStatus, healthCallout);
    }

    private static BeginnerHomeRecommendation BuildRecommendation(BeginnerHomeSnapshot snapshot)
    {
        if (snapshot.TopicCount == 0)
        {
            return new BeginnerHomeRecommendation(
                Label: "Start here",
                Title: "Create your first topic",
                Description: "Topics are the channels that carry your messages. Start by creating one simple channel.",
                ActionText: "Create topic",
                Route: NavConstants.BeginnerCreateTopic,
                Color: Color.Success);
        }

        if (snapshot.ConsumerCount == 0)
        {
            return new BeginnerHomeRecommendation(
                Label: "Next step",
                Title: "Add a consumer",
                Description: "Now that you have topics, add a consumer so another app can start reading from them.",
                ActionText: "Create consumer",
                Route: NavConstants.BeginnerCreateConsumer,
                Color: Color.Info);
        }

        if (snapshot.DlqCount > 0)
        {
            return new BeginnerHomeRecommendation(
                Label: "Needs attention",
                Title: "Review failed messages",
                Description: "A few messages need attention before you keep expanding your setup.",
                ActionText: "Open DLQ",
                Route: NavConstants.BeginnerDlq,
                Color: Color.Warning);
        }

        return new BeginnerHomeRecommendation(
            Label: "Try it now",
            Title: "Send a test message",
            Description: "Your basics are in place. Send a message to confirm the flow is working the way you expect.",
            ActionText: "Send message",
            Route: NavConstants.BeginnerSendMessage,
            Color: Color.Primary);
    }
}

public sealed record BeginnerHomeViewState(
    BeginnerHomeRecommendation RecommendedStep,
    BeginnerWorkspaceStatus WorkspaceStatus,
    BeginnerHealthCallout HealthCallout);

public sealed record BeginnerHomeRecommendation(
    string Label,
    string Title,
    string Description,
    string ActionText,
    string Route,
    Color Color);

public sealed record BeginnerWorkspaceStatus(
    string Text,
    Color Color);

public sealed record BeginnerHealthCallout(
    string Kicker,
    string Title,
    string Description,
    string ActionText,
    string Route,
    Color ActionColor,
    Variant ActionVariant);