using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.KvObjectStore;

public interface IKvObjectStoreDomainService
{
    IReadOnlyList<KvBucketSummaryDto> FilterKvBuckets(IReadOnlyList<KvBucketSummaryDto> buckets, string searchText);
    IReadOnlyList<ObjectBucketSummaryDto> FilterObjectBuckets(IReadOnlyList<ObjectBucketSummaryDto> buckets, string searchText);
    long GetTotalKvKeys(IReadOnlyList<KvBucketSummaryDto> buckets);
    long GetTotalObjectBytes(IReadOnlyList<ObjectBucketSummaryDto> buckets);
    string GetEmptyStateMessage(int totalCount, string label);
    string GetShowingSummary(int filteredCount, int totalCount, string label);
    string FormatBytes(long bytes);
}

public sealed class KvObjectStoreDomainService : IKvObjectStoreDomainService
{
    public IReadOnlyList<KvBucketSummaryDto> FilterKvBuckets(IReadOnlyList<KvBucketSummaryDto> buckets, string searchText)
        => FilterBuckets(buckets, searchText, static bucket => bucket.BucketName).ToList();

    public IReadOnlyList<ObjectBucketSummaryDto> FilterObjectBuckets(IReadOnlyList<ObjectBucketSummaryDto> buckets, string searchText)
        => FilterBuckets(buckets, searchText, static bucket => bucket.BucketName).ToList();

    public long GetTotalKvKeys(IReadOnlyList<KvBucketSummaryDto> buckets)
        => buckets.Sum(bucket => (long)bucket.KeyCount);

    public long GetTotalObjectBytes(IReadOnlyList<ObjectBucketSummaryDto> buckets)
        => buckets.Sum(bucket => bucket.TotalSizeBytes);

    public string GetEmptyStateMessage(int totalCount, string label)
        => totalCount == 0
            ? $"No {label} found."
            : $"No {label} match the current filters.";

    public string GetShowingSummary(int filteredCount, int totalCount, string label)
        => $"Showing {filteredCount} of {totalCount} {label}.";

    public string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
    };

    private static IEnumerable<TBucket> FilterBuckets<TBucket>(
        IReadOnlyList<TBucket> buckets,
        string searchText,
        Func<TBucket, string?> nameSelector)
    {
        if (string.IsNullOrWhiteSpace(searchText))
            return buckets;

        return buckets.Where(bucket =>
        {
            var name = nameSelector(bucket);
            return !string.IsNullOrWhiteSpace(name)
                && name.Contains(searchText, StringComparison.OrdinalIgnoreCase);
        });
    }
}