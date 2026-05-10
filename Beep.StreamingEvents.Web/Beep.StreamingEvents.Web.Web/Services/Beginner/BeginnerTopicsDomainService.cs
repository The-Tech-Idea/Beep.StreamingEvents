using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerTopicsDomainService
{
    BeginnerTopicsViewState BuildViewState(IReadOnlyList<TopicSummaryDto> topics, string clusterId, bool loadFailed);
    Color GetPartitionColor(int partitionCount);
}

public sealed class BeginnerTopicsDomainService : IBeginnerTopicsDomainService
{
    public BeginnerTopicsViewState BuildViewState(IReadOnlyList<TopicSummaryDto> topics, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerTopicsViewState(
                TotalPartitions: 0,
                RecommendedMetricValue: "Retry",
                RecommendedStep: new BeginnerTopicsRecommendation(
                    Label: "Refresh first",
                    Title: "Reload your topics",
                    Description: "We could not load your topics right now. Retry this page before making changes based on the summary.",
                    ActionText: "Retry topics",
                    PrimaryRoute: NavConstants.BeginnerClusterMyTopics(clusterId),
                    SecondaryRoute: NavConstants.BeginnerClusterCreateTopic(clusterId),
                    Color: Color.Warning));
        }

        var totalPartitions = topics.Sum(topic => topic.PartitionCount);

        if (topics.Count == 0)
        {
            return new BeginnerTopicsViewState(
                TotalPartitions: 0,
                RecommendedMetricValue: "Create one",
                RecommendedStep: new BeginnerTopicsRecommendation(
                    Label: "Start here",
                    Title: "Create your first topic",
                    Description: "Topics are the foundation of message streaming. Start by creating one topic for your first flow.",
                    ActionText: "Create topic",
                    PrimaryRoute: NavConstants.BeginnerClusterCreateTopic(clusterId),
                    SecondaryRoute: NavConstants.BeginnerClusterSendMessage(clusterId),
                    Color: Color.Success));
        }

        return new BeginnerTopicsViewState(
            TotalPartitions: totalPartitions,
            RecommendedMetricValue: "Send message",
            RecommendedStep: new BeginnerTopicsRecommendation(
                Label: "Next step",
                Title: "Send a message through one of these topics",
                Description: "You already have channels ready. Send a test message now to verify the flow is working.",
                ActionText: "Send message",
                PrimaryRoute: NavConstants.BeginnerClusterSendMessage(clusterId),
                SecondaryRoute: NavConstants.BeginnerClusterCreateConsumer(clusterId),
                Color: Color.Primary));
    }

    public Color GetPartitionColor(int partitionCount)
        => partitionCount > 0 ? Color.Success : Color.Warning;
}

public sealed record BeginnerTopicsViewState(
    int TotalPartitions,
    string RecommendedMetricValue,
    BeginnerTopicsRecommendation RecommendedStep);

public sealed record BeginnerTopicsRecommendation(
    string Label,
    string Title,
    string Description,
    string ActionText,
    string PrimaryRoute,
    string SecondaryRoute,
    Color Color);