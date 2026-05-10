using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerConsumersDomainService
{
    BeginnerConsumersViewState BuildViewState(IReadOnlyList<ConsumerGroupSummaryDto> consumers, string clusterId, bool loadFailed);
    bool NeedsAttention(ConsumerGroupSummaryDto consumer);
    Color GetStateColor(string? state);
}

public sealed class BeginnerConsumersDomainService : IBeginnerConsumersDomainService
{
    public BeginnerConsumersViewState BuildViewState(IReadOnlyList<ConsumerGroupSummaryDto> consumers, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerConsumersViewState(
                TotalMembers: 0,
                AttentionCount: 0,
                RecommendedStep: new BeginnerConsumersRecommendation(
                    Label: "Refresh first",
                    Title: "Reload your consumer groups",
                    Description: "We could not load your consumer groups right now. Retry the page before acting on the summary.",
                    ActionText: "Retry consumers",
                    PrimaryRoute: NavConstants.BeginnerClusterMyConsumers(clusterId),
                    OpenInAdvanced: false,
                    Color: Color.Warning));
        }

        var totalMembers = consumers.Sum(consumer => consumer.MemberCount);
        var attentionGroup = consumers.FirstOrDefault(NeedsAttention);
        var attentionCount = consumers.Count(NeedsAttention);

        if (consumers.Count == 0)
        {
            return new BeginnerConsumersViewState(
                TotalMembers: 0,
                AttentionCount: 0,
                RecommendedStep: new BeginnerConsumersRecommendation(
                    Label: "Start here",
                    Title: "Create your first consumer",
                    Description: "Create a consumer group so messages from your topics can be read by another app.",
                    ActionText: "Create consumer",
                    PrimaryRoute: NavConstants.BeginnerClusterCreateConsumer(clusterId),
                    OpenInAdvanced: false,
                    Color: Color.Success));
        }

        if (attentionGroup is not null)
        {
            return new BeginnerConsumersViewState(
                TotalMembers: totalMembers,
                AttentionCount: attentionCount,
                RecommendedStep: new BeginnerConsumersRecommendation(
                    Label: "Needs attention",
                    Title: "Review a consumer group that needs attention",
                    Description: "At least one group has lag or a non-stable state. Use advanced details for deeper inspection.",
                    ActionText: "Review group",
                    PrimaryRoute: NavConstants.ConsumerDetail(attentionGroup.GroupId),
                    OpenInAdvanced: true,
                    Color: Color.Warning));
        }

        return new BeginnerConsumersViewState(
            TotalMembers: totalMembers,
            AttentionCount: 0,
            RecommendedStep: new BeginnerConsumersRecommendation(
                Label: "Looks healthy",
                Title: "Your consumer groups are ready",
                Description: "Your groups look healthy. Send another message to keep testing the flow.",
                ActionText: "Send message",
                PrimaryRoute: NavConstants.BeginnerClusterSendMessage(clusterId),
                OpenInAdvanced: false,
                Color: Color.Success));
    }

    public bool NeedsAttention(ConsumerGroupSummaryDto consumer)
        => consumer.TotalLag > 0 || !string.Equals(consumer.State, "Stable", StringComparison.OrdinalIgnoreCase);

    public Color GetStateColor(string? state)
        => state switch
        {
            "Stable" => Color.Success,
            "Empty" => Color.Warning,
            _ => Color.Error
        };
}

public sealed record BeginnerConsumersViewState(
    int TotalMembers,
    int AttentionCount,
    BeginnerConsumersRecommendation RecommendedStep);

public sealed record BeginnerConsumersRecommendation(
    string Label,
    string Title,
    string Description,
    string ActionText,
    string PrimaryRoute,
    bool OpenInAdvanced,
    Color Color);