using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Store.KvObjectStore;

// ── KV Buckets ────────────────────────────────────────────────────────────────
public sealed record LoadKvBucketsAction;
public sealed record LoadKvBucketsSuccessAction(IReadOnlyList<KvBucketSummaryDto> Items);
public sealed record LoadKvBucketsFailedAction(string Error);

public sealed record CreateKvBucketAction(CreateKvBucketViewModel Vm);
public sealed record CreateKvBucketSuccessAction(KvBucketDetailDto Bucket);
public sealed record CreateKvBucketFailedAction(string Error);

public sealed record LoadKvBucketDetailAction(string BucketName);
public sealed record LoadKvBucketDetailSuccessAction(KvBucketDetailDto Bucket);
public sealed record LoadKvBucketDetailFailedAction(string Error);

public sealed record DeleteKvBucketAction(string BucketName);
public sealed record DeleteKvBucketSuccessAction(string BucketName);
public sealed record DeleteKvBucketFailedAction(string Error);

// ── Object Buckets ────────────────────────────────────────────────────────────
public sealed record LoadObjectBucketsAction;
public sealed record LoadObjectBucketsSuccessAction(IReadOnlyList<ObjectBucketSummaryDto> Items);
public sealed record LoadObjectBucketsFailedAction(string Error);

public sealed record CreateObjectBucketAction(CreateObjectBucketViewModel Vm);
public sealed record CreateObjectBucketSuccessAction(ObjectBucketDetailDto Bucket);
public sealed record CreateObjectBucketFailedAction(string Error);

public sealed record LoadObjectBucketDetailAction(string BucketName);
public sealed record LoadObjectBucketDetailSuccessAction(ObjectBucketDetailDto Bucket);
public sealed record LoadObjectBucketDetailFailedAction(string Error);

public sealed record DeleteObjectBucketAction(string BucketName);
public sealed record DeleteObjectBucketSuccessAction(string BucketName);
public sealed record DeleteObjectBucketFailedAction(string Error);
