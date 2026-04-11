namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class KvBucketDetailDto
{
    public string  BucketName          { get; set; }
    public int     MaxHistoryPerKey    { get; set; }
    public double? TtlSeconds          { get; set; }
    public long?   MaxBucketSizeBytes  { get; set; }
    public int?    MaxKeys             { get; set; }
    public long    KeyCount            { get; set; }
    public long    TotalRevisions      { get; set; }
    public long    SizeBytes           { get; set; }
}
