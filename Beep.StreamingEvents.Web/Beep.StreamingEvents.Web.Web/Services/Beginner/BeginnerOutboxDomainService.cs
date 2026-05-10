using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerOutboxDomainService
{
    BeginnerOutboxViewState BuildViewState(IReadOnlyList<OutboxEntryDto> entries, string clusterId, bool loadFailed);
    Color GetStatusColor(string? status);
    string FormatRelativeTime(DateTimeOffset queuedAt);
}

public sealed class BeginnerOutboxDomainService : IBeginnerOutboxDomainService
{
    public BeginnerOutboxViewState BuildViewState(IReadOnlyList<OutboxEntryDto> entries, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerOutboxViewState(
                Summary: new BeginnerOutboxSummary(
                    Kicker: "Connection issue",
                    Title: "We could not load outbox delivery status",
                    Description: "Retry after checking admin connectivity, or return to the reliability overview for a broader health view.",
                    Color: Color.Warning,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    PendingCount: 0,
                    DeliveredCount: 0,
                    FailedCount: 0,
                    AffectedTopicCount: 0),
                EmptyState: new BeginnerOutboxEmptyState(
                    Title: "Outbox status is unavailable",
                    Description: "The delivery backlog could not be loaded right now."));
        }

        var pendingCount = entries.Count(entry => IsStatus(entry.Status, "pending"));
        var deliveredCount = entries.Count(entry => IsStatus(entry.Status, "sent"));
        var failedCount = entries.Count(entry => IsStatus(entry.Status, "failed"));
        var affectedTopicCount = entries
            .Select(entry => entry.Topic)
            .Where(topic => !string.IsNullOrWhiteSpace(topic))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        if (entries.Count == 0)
        {
            return new BeginnerOutboxViewState(
                Summary: new BeginnerOutboxSummary(
                    Kicker: "Healthy",
                    Title: "The outbox is clear",
                    Description: "All queued messages have already been delivered. If a save operation stalls later, return here to confirm the backlog state.",
                    Color: Color.Success,
                    ActionText: "Open reliability overview",
                    ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                    PendingCount: 0,
                    DeliveredCount: 0,
                    FailedCount: 0,
                    AffectedTopicCount: 0),
                EmptyState: new BeginnerOutboxEmptyState(
                    Title: "Outbox is clear",
                    Description: "All messages have been sent successfully."));
        }

        var description = pendingCount > 0
            ? $"{pendingCount} queued message(s) are still waiting for delivery across {affectedTopicCount} topic(s). Watch whether the backlog is shrinking before you treat it as a fault."
            : failedCount > 0
                ? $"The queue is not growing, but {failedCount} entry or entries show a failed status and need follow-up."
                : "Delivery is flowing normally. Review recent entries below if you are checking a specific save or publish operation.";

        return new BeginnerOutboxViewState(
            Summary: new BeginnerOutboxSummary(
                Kicker: pendingCount > 0 ? "Watch backlog" : "Stable",
                Title: pendingCount > 0 ? "Delivery is still catching up" : "Outbox delivery looks healthy",
                Description: description,
                Color: pendingCount > 0 ? Color.Warning : Color.Success,
                ActionText: "Open reliability overview",
                ActionRoute: NavConstants.BeginnerClusterReliability(clusterId),
                PendingCount: pendingCount,
                DeliveredCount: deliveredCount,
                FailedCount: failedCount,
                AffectedTopicCount: affectedTopicCount),
            EmptyState: new BeginnerOutboxEmptyState(
                Title: "Outbox is clear",
                Description: "All messages have been sent successfully."));
    }

    public Color GetStatusColor(string? status) => status?.ToLowerInvariant() switch
    {
        "sent" => Color.Success,
        "pending" => Color.Warning,
        "failed" => Color.Error,
        _ => Color.Default
    };

    public string FormatRelativeTime(DateTimeOffset queuedAt)
    {
        var span = DateTimeOffset.UtcNow - queuedAt;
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

    private static bool IsStatus(string? status, string expected)
        => string.Equals(status, expected, StringComparison.OrdinalIgnoreCase);
}

public sealed record BeginnerOutboxViewState(BeginnerOutboxSummary Summary, BeginnerOutboxEmptyState EmptyState);

public sealed record BeginnerOutboxSummary(
    string Kicker,
    string Title,
    string Description,
    Color Color,
    string ActionText,
    string ActionRoute,
    int PendingCount,
    int DeliveredCount,
    int FailedCount,
    int AffectedTopicCount);

public sealed record BeginnerOutboxEmptyState(string Title, string Description);