namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── KV Bucket DTOs ────────────────────────────────────────────────────────────

public sealed class KvBucketSummaryDto
{
    public string BucketName { get; set; }
    public long   KeyCount { get; set; }
    public long   TotalRevisions { get; set; }
    public long   SizeBytes { get; set; }
}

public sealed class KvBucketDetailDto
{
    public string BucketName { get; set; }
    public int    MaxHistoryPerKey { get; set; }
    public double? TtlSeconds { get; set; }
    public long?  MaxBucketSizeBytes { get; set; }
    public int?   MaxKeys { get; set; }
    public long   KeyCount { get; set; }
    public long   TotalRevisions { get; set; }
    public long   SizeBytes { get; set; }
}

public sealed class CreateKvBucketViewModel
{
    public string BucketName { get; set; }
    public int    MaxHistoryPerKey { get; set; } = 1;
    public double? TtlSeconds { get; set; }
    public long?  MaxBucketSizeBytes { get; set; }
    public int?   MaxKeys { get; set; }
}

// ── Object Bucket DTOs ────────────────────────────────────────────────────────

public sealed class ObjectBucketSummaryDto
{
    public string BucketName { get; set; }
    public long   ObjectCount { get; set; }
    public long   TotalSizeBytes { get; set; }
}

public sealed class ObjectBucketDetailDto
{
    public string BucketName { get; set; }
    public int    DefaultChunkSizeBytes { get; set; }
    public long?  MaxObjectSizeBytes { get; set; }
    public long   ObjectCount { get; set; }
    public long   TotalSizeBytes { get; set; }
}

public sealed class CreateObjectBucketViewModel
{
    public string BucketName { get; set; }
    public int    DefaultChunkSizeBytes { get; set; } = 128 * 1024;
    public long?  MaxObjectSizeBytes { get; set; }
}

// ── KV Key Entry (for direct key-level reads/writes) ──────────────────────────

public sealed class KvEntryDto
{
    public string  Bucket   { get; set; } = "";
    public string  Key      { get; set; } = "";
    public string? Value    { get; set; }
    public long    Revision { get; set; }
}
