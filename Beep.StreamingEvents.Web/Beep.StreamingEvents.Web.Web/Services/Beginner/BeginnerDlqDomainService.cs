using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerDlqDomainService
{
    BeginnerDlqViewState BuildViewState(IReadOnlyList<DlqEntryDto> entries, string clusterId, bool loadFailed);
    string FormatRelativeTime(DateTimeOffset failedAt);
}

public sealed class BeginnerDlqDomainService : IBeginnerDlqDomainService
{
    public BeginnerDlqViewState BuildViewState(IReadOnlyList<DlqEntryDto> entries, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerDlqViewState(
                Summary: new BeginnerDlqSummary(
                    Kicker: "Connection issue",
                    Title: "We could not load failed messages",
                    Description: "Retry this page after checking the admin connection, or return to the beginner reliability overview for a broader status check.",
                    Color: Color.Warning,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    AffectedTopicCount: 0,
                    HighestRetryCount: 0),
                EmptyState: new BeginnerDlqEmptyState(
                    Title: "Failed messages are unavailable",
                    Description: "The DLQ view could not be loaded right now."));
        }

        if (entries.Count == 0)
        {
            return new BeginnerDlqViewState(
                Summary: new BeginnerDlqSummary(
                    Kicker: "Healthy",
                    Title: "No failed messages are waiting",
                    Description: "Everything is running smoothly right now. If a delivery issue appears later, this page becomes the first recovery stop.",
                    Color: Color.Success,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    AffectedTopicCount: 0,
                    HighestRetryCount: 0),
                EmptyState: new BeginnerDlqEmptyState(
                    Title: "No failed messages",
                    Description: "Everything is running smoothly! All messages have been processed successfully."));
        }

        var affectedTopicCount = entries
            .Select(entry => entry.Topic)
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var highestRetryCount = entries.Max(entry => entry.RetryCount);

        return new BeginnerDlqViewState(
            Summary: new BeginnerDlqSummary(
                Kicker: "Needs attention",
                Title: "Start with the newest failed messages",
                Description: $"{entries.Count} failed message(s) are waiting across {affectedTopicCount} topic(s). Retry the newest entries first, then discard only the ones you know are safe to drop.",
                Color: Color.Warning,
                ActionText: "Open reliability overview",
                ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                AffectedTopicCount: affectedTopicCount,
                HighestRetryCount: highestRetryCount),
            EmptyState: new BeginnerDlqEmptyState(
                Title: "No failed messages",
                Description: "Everything is running smoothly! All messages have been processed successfully."));
    }

    public string FormatRelativeTime(DateTimeOffset failedAt)
    {
        var span = DateTimeOffset.UtcNow - failedAt;
        if (span.TotalDays >= 1)
        {
            return $"{(int)span.TotalDays}d ago";
        }

        if (span.TotalHours >= 1)
        {
            return $"{(int)span.TotalHours}h ago";
        }

        return $"{Math.Max(1, (int)span.TotalMinutes)}m ago";
    }
}

public sealed record BeginnerDlqViewState(BeginnerDlqSummary Summary, BeginnerDlqEmptyState EmptyState);

public sealed record BeginnerDlqSummary(
    string Kicker,
    string Title,
    string Description,
    Color Color,
    string ActionText,
    string ActionRoute,
    int AffectedTopicCount,
    int HighestRetryCount);

public sealed record BeginnerDlqEmptyState(string Title, string Description);