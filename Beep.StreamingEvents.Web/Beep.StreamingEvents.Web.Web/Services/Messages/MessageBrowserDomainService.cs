using Beep.StreamingEvents.Web.Web.Store.Messages;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Messages;

public interface IMessageBrowserDomainService
{
    IReadOnlyList<TopicSummaryDto> FilterTopics(IReadOnlyList<TopicSummaryDto> topics, string? searchText);
    MessageFilterViewModel CreateDefaultFilter(MessageFilterViewModel currentFilter);
    MessageFilterViewModel BuildRequestFilter(MessageFilterViewModel filter, DateRange timeRange, long? fromOffsetOverride = null);
    long GetTailStartOffset(IReadOnlyList<MessageDto> messages, long fromOffset);
    string? FormatTimeRange(DateRange timeRange);
    string FormatSize(long bytes);
    string FormatCount(long count);
}

public sealed class MessageBrowserDomainService : IMessageBrowserDomainService
{
    public IReadOnlyList<TopicSummaryDto> FilterTopics(IReadOnlyList<TopicSummaryDto> topics, string? searchText)
    {
        IEnumerable<TopicSummaryDto> filtered = topics;

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            filtered = filtered.Where(topic =>
                topic.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }

        return filtered
            .OrderBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public MessageFilterViewModel CreateDefaultFilter(MessageFilterViewModel currentFilter)
    {
        var pageSize = currentFilter.PageSize <= 0 ? 50 : currentFilter.PageSize;
        return new MessageFilterViewModel { PageSize = pageSize };
    }

    public MessageFilterViewModel BuildRequestFilter(MessageFilterViewModel filter, DateRange timeRange, long? fromOffsetOverride = null)
        => new()
        {
            PageSize = Math.Clamp(filter.PageSize <= 0 ? 50 : filter.PageSize, 1, 10_000),
            FromOffset = Math.Max(0, fromOffsetOverride ?? filter.FromOffset),
            KeyFilter = NormalizeFilterTerm(filter.KeyFilter),
            ValueFilter = NormalizeFilterTerm(filter.ValueFilter),
            HeaderFilter = NormalizeFilterTerm(filter.HeaderFilter),
            FromTimestamp = ToRangeStart(timeRange.Start),
            ToTimestamp = ToRangeEnd(timeRange.End),
        };

    public long GetTailStartOffset(IReadOnlyList<MessageDto> messages, long fromOffset)
        => messages.Count == 0
            ? Math.Max(0, fromOffset)
            : Math.Max(fromOffset, messages[^1].Offset + 1);

    public string? FormatTimeRange(DateRange timeRange)
    {
        if (!timeRange.Start.HasValue && !timeRange.End.HasValue)
            return null;

        var from = timeRange.Start?.ToString("yyyy-MM-dd") ?? "Any";
        var to = timeRange.End?.ToString("yyyy-MM-dd") ?? "Any";
        return $"{from} to {to}";
    }

    public string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024):F1} MB"
    };

    public string FormatCount(long count) => count switch
    {
        >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
        >= 1_000 => $"{count / 1_000.0:F1}k",
        _ => count.ToString()
    };

    private static string? NormalizeFilterTerm(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTimeOffset? ToRangeStart(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        var local = DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Local);
        return new DateTimeOffset(local);
    }

    private static DateTimeOffset? ToRangeEnd(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        var local = DateTime.SpecifyKind(value.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Local);
        return new DateTimeOffset(local);
    }
}