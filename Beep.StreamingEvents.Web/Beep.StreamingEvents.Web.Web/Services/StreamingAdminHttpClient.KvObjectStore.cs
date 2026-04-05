using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // ── KV Buckets ──────────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<KvBucketSummaryDto>>> ListKvBucketsAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<KvBucketSummaryDto>>("/api/v1/kv", ct);

    public Task<OperationResult<KvBucketDetailDto>> CreateKvBucketAsync(CreateKvBucketViewModel vm, CancellationToken ct = default)
        => PostAsync<CreateKvBucketViewModel, KvBucketDetailDto>("/api/v1/kv", vm, ct);

    public Task<OperationResult<KvBucketDetailDto>> GetKvBucketStatusAsync(string bucketName, CancellationToken ct = default)
        => GetAsync<KvBucketDetailDto>($"/api/v1/kv/{Uri.EscapeDataString(bucketName)}", ct);

    public Task<OperationResult<bool>> DeleteKvBucketAsync(string bucketName, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/kv/{Uri.EscapeDataString(bucketName)}", ct);

    // ── Object Buckets ──────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<ObjectBucketSummaryDto>>> ListObjectBucketsAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ObjectBucketSummaryDto>>("/api/v1/objects", ct);

    public Task<OperationResult<ObjectBucketDetailDto>> CreateObjectBucketAsync(CreateObjectBucketViewModel vm, CancellationToken ct = default)
        => PostAsync<CreateObjectBucketViewModel, ObjectBucketDetailDto>("/api/v1/objects", vm, ct);

    public Task<OperationResult<ObjectBucketDetailDto>> GetObjectBucketStatusAsync(string bucketName, CancellationToken ct = default)
        => GetAsync<ObjectBucketDetailDto>($"/api/v1/objects/{Uri.EscapeDataString(bucketName)}", ct);

    public Task<OperationResult<bool>> DeleteObjectBucketAsync(string bucketName, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/objects/{Uri.EscapeDataString(bucketName)}", ct);
}
