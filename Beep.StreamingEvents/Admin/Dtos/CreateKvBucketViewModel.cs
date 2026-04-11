namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class CreateKvBucketViewModel
{
    public string  BucketName         { get; set; }
    public int     MaxHistoryPerKey   { get; set; } = 1;
    public double? TtlSeconds         { get; set; }
    public long?   MaxBucketSizeBytes { get; set; }
    public int?    MaxKeys            { get; set; }
}
